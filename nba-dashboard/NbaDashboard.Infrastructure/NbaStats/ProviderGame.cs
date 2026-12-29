using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using NbaDashboard.Core;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Infrastructure.NbaStats;

/// <summary>
/// One game as the NBA's v3 feeds describe it. Anything the feed leaves out, or that does not add up, is
/// null or empty. Periods are points by quarter with overtimes last, and always sum to the score.
/// </summary>
public sealed record ProviderGame(
    string Id, string Status, DateTime? Tipoff, bool? NeutralSite, string Arena,
    int HomeTeamId, int VisitorTeamId, int? HomeScore, int? VisitorScore,
    int? Period, string? Clock, IReadOnlyList<int> HomePeriods, IReadOnlyList<int> VisitorPeriods);

/// <summary>AllRead is false when a listed game could not be read, so the list must not pass as complete.</summary>
public sealed record ProviderSlate(IReadOnlyList<ProviderGame> Games, bool AllRead);

/// <summary>
/// Reads scoreboardv3 and boxscoresummaryv3. The format comes from the nba_api project's documentation and
/// has not been checked against a live reply. One odd game or field never spoils the rest.
/// </summary>
public static partial class ProviderFeed
{
    public const string Scheduled = "Scheduled", InProgress = "In Progress", Final = "Final", Postponed = "Postponed";

    /// <summary>Null when the reply is not a readable scoreboard for that day. No games is an empty list.</summary>
    public static async Task<ProviderSlate?> ScoreboardAsync(NbaStatsClient nba, DateOnly day, CancellationToken ct) =>
        ReadScoreboard(await nba.GetAsync<JsonElement?>("scoreboardv3", new()
        {
            ["GameDate"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["LeagueID"] = "00",
        }, ct), day);

    /// <summary>Null when the reply is not a readable summary of that game.</summary>
    public static async Task<ProviderGame?> SummaryAsync(NbaStatsClient nba, string gameId, CancellationToken ct) =>
        ReadSummary(await nba.GetAsync<JsonElement?>("boxscoresummaryv3", new() { ["GameID"] = gameId }, ct), gameId);

    public static ProviderSlate? ReadScoreboard(JsonElement? reply, DateOnly day)
    {
        if (Get(reply, "scoreboard") is not { } board || Get(board, "games") is not { ValueKind: JsonValueKind.Array } listed) return null;
        // An answer for another day would put the wrong games on the page.
        if (Text(board, "gameDate") is not { Length: >= 10 } date || date[..10] != day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) return null;
        var games = listed.EnumerateArray()
            .Select(game => Read(game, Number(Get(game, "homeTeam"), "teamId"), Number(Get(game, "awayTeam"), "teamId")))
            .ToList();
        var read = games.OfType<ProviderGame>().DistinctBy(game => game.Id).ToList();
        return read.Count == 0 && games.Count > 0 ? null : new(read, read.Count == games.Count);
    }

    public static ProviderGame? ReadSummary(JsonElement? reply, string gameId)
    {
        if (Get(reply, "boxScoreSummary") is not { } summary) return null;
        var game = Read(summary,
            Number(summary, "homeTeamId") ?? Number(Get(summary, "homeTeam"), "teamId"),
            Number(summary, "awayTeamId") ?? Number(Get(summary, "awayTeam"), "teamId"));
        return game?.Id == gameId ? game : null;
    }

    private static ProviderGame? Read(JsonElement game, int? homeId, int? visitorId)
    {
        if (Text(game, "gameId") is not { Length: 10 } id || homeId is not > 0 || visitorId is not > 0 || homeId == visitorId) return null;
        var text = Text(game, "gameStatusText")?.Trim() ?? "";
        var status = ScoreboardStatus.CalledOff(text) ? Postponed : Number(game, "gameStatus") switch
        {
            1 => Scheduled,
            2 => InProgress,
            3 => Final,
            _ => null,
        };
        if (status == null) return null;

        var begun = status is InProgress or Final;
        var (home, visitor) = (Get(game, "homeTeam"), Get(game, "awayTeam"));
        var homeScore = begun ? Number(home, "score") : null;
        var visitorScore = begun ? Number(visitor, "score") : null;
        // A started game needs both scores, and no NBA game ends level.
        if (begun && (homeScore is not >= 0 || visitorScore is not >= 0)) return null;
        if (status == Final && homeScore == visitorScore) return null;

        var period = begun && Number(game, "period") is > 0 and < 20 and var current ? current : (int?)null;
        var (homePeriods, visitorPeriods) = (Periods(home, period), Periods(visitor, period));
        if (!AddUp(homePeriods, visitorPeriods, homeScore, visitorScore, status == Final)) (homePeriods, visitorPeriods) = ([], []);

        return new(id, status, Tip(game, text), Flag(game, "isNeutral"), Text(Get(game, "arena"), "arenaName")?.Trim() ?? "",
            homeId.Value, visitorId.Value, homeScore, visitorScore,
            period, status == InProgress ? Clock(Text(game, "gameClock"), text) : null, homePeriods, visitorPeriods);
    }

    /// <summary>Points by period are only worth showing when they are all there and match the score.</summary>
    public static bool AddUp(IReadOnlyList<int> home, IReadOnlyList<int> visitor, int? homeScore, int? visitorScore, bool over)
    {
        if (home.Count == 0 || home.Count != visitor.Count || (over && home.Count < 4)) return false;
        if (home.Any(p => p < 0) || visitor.Any(p => p < 0) || home.Sum() != homeScore || visitor.Sum() != visitorScore) return false;
        // Overtime only follows a level score.
        for (var i = 4; i < home.Count; i++)
            if (home.Take(i).Sum() != visitor.Take(i).Sum()) return false;
        return true;
    }

    /// <summary>In order from the first quarter. The feed can list quarters that have not started, with zeros.</summary>
    private static List<int> Periods(JsonElement? team, int? current)
    {
        if (Get(team, "periods") is not { ValueKind: JsonValueKind.Array } listed) return [];
        var rows = listed.EnumerateArray().Select(row => (Period: Number(row, "period"), Score: Number(row, "score")))
            .Where(row => current == null || row.Period <= current)
            .OrderBy(row => row.Period).ToList();
        return rows.Select((row, i) => row.Period == i + 1 && row.Score != null).All(ok => ok) ? rows.Select(row => row.Score!.Value).ToList() : [];
    }

    /// <summary>UTC. Null when none is set, because the feed fills gameTimeUTC with a placeholder then.</summary>
    private static DateTime? Tip(JsonElement game, string status)
    {
        if (status.StartsWith("TBD", StringComparison.OrdinalIgnoreCase)) return null;
        if (!DateTime.TryParse(Text(game, "gameTimeUTC"), CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc) || utc.Year < 1946) return null;
        return TimeZoneInfo.ConvertTimeFromUtc(utc, NbaCalendar.Eastern).TimeOfDay == TimeSpan.Zero ? null : utc;
    }

    [GeneratedRegex(@"^PT(?:(\d+)M)?(?:(\d+)(?:\.(\d+))?S)?$")]
    private static partial Regex Duration();

    /// <summary>"PT07M38.00S" becomes "7:38". Between periods the clock reads "0:00".</summary>
    private static string? Clock(string? clock, string status)
    {
        if (status.StartsWith("Half", StringComparison.OrdinalIgnoreCase) || status.StartsWith("End", StringComparison.OrdinalIgnoreCase)) return "0:00";
        var match = Duration().Match(clock?.Trim() ?? "");
        if (!match.Success || (!match.Groups[1].Success && !match.Groups[2].Success)) return null;
        int Part(int group) => int.TryParse(match.Groups[group].Value, out var value) ? value : 0;
        if (Part(1) > 12 || Part(2) > 59) return null;
        // "0:00" says the period is over, so a last fraction of a second must not read that way.
        return Part(1) + Part(2) == 0 && Part(3) > 0 ? "0:01" : $"{Part(1)}:{Part(2):00}";
    }

    private static JsonElement? Get(JsonElement? parent, string name) =>
        parent is { ValueKind: JsonValueKind.Object } node && node.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static string? Text(JsonElement? parent, string name) =>
        Get(parent, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? Number(JsonElement? parent, string name) => Get(parent, name) switch
    {
        { ValueKind: JsonValueKind.Number } value when value.TryGetInt32(out var number) => number,
        { ValueKind: JsonValueKind.String } value when int.TryParse(value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };

    /// <summary>Null for anything but a plain yes or no. Guessing "no" would claim a home court.</summary>
    private static bool? Flag(JsonElement? parent, string name) => Get(parent, name) switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        { ValueKind: JsonValueKind.String } value when bool.TryParse(value.GetString(), out var flag) => flag,
        _ => null,
    };
}
