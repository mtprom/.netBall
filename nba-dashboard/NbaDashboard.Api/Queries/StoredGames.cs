using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Api.Queries;

/// <summary>What the stored finals and scoreboards can prove. Nothing here calls the NBA.</summary>
public static class StoredGames
{
    public const string DateFormat = "yyyy-MM-dd";

    public sealed record ListedGame(string Id, int HomeTeamId, int VisitorTeamId, bool Postponed, bool Began);

    /// <summary>One final, and what it means for either team in it.</summary>
    public sealed record FinalScore(string Id, DateTime Date, int Season, int HomeTeamId, int VisitorTeamId, int HomeScore, int VisitorScore)
    {
        public int Margin => Math.Abs(HomeScore - VisitorScore);
        public int Total => HomeScore + VisitorScore;
        public int Winner => HomeScore > VisitorScore ? HomeTeamId : VisitorTeamId;
        public bool Involves(int teamId) => HomeTeamId == teamId || VisitorTeamId == teamId;
        public int For(int teamId) => HomeTeamId == teamId ? HomeScore : VisitorScore;
        public int Against(int teamId) => HomeTeamId == teamId ? VisitorScore : HomeScore;
    }

    public sealed record BoxTotal(string GameId, int TeamId, int Rebounds, int Assists);

    /// <summary>
    /// Stored finals. The worker marks a game Final before checking its box score, so a failed download can
    /// leave 0-0, or a score for one team only. No NBA game ends level or with a team on zero.
    /// </summary>
    public static IQueryable<Game> Finals(AppDbContext db) =>
        db.Games.AsNoTracking().Where(g => g.Status == "Final"
            && g.HomeScore > 0 && g.VisitorScore > 0 && g.HomeScore != g.VisitorScore);

    public static IQueryable<FinalScore> Scores(this IQueryable<Game> games) =>
        games.Select(g => new FinalScore(g.Id, g.Date, g.Season.Year, g.HomeTeamId, g.VisitorTeamId, g.HomeScore, g.VisitorScore));

    /// <summary>
    /// Player rows from finals the player entered. A box score also lists the players who sat out, with
    /// zero minutes, and those rows must not count as games played.
    /// </summary>
    public static IQueryable<PlayerGameStats> Appearances(AppDbContext db) =>
        db.PlayerGameStats.Where(s => s.Minutes > 0 && s.Game.Status == "Final"
            && s.Game.HomeScore > 0 && s.Game.VisitorScore > 0 && s.Game.HomeScore != s.Game.VisitorScore);

    /// <summary>
    /// One season row per player. The provider lists a player under the latest team only, so the row for a
    /// team the player left stays behind and stops updating.
    /// </summary>
    public static IEnumerable<PlayerSeasonStats> LatestPerPlayer(IEnumerable<PlayerSeasonStats> season) =>
        season.GroupBy(s => s.PlayerId)
            .Select(g => g.OrderByDescending(s => s.UpdatedAt).ThenByDescending(s => s.GamesPlayed).ThenByDescending(s => s.Id).First());

    /// <summary>
    /// Points over twice the shooting possessions, from totals. Averaging each game's rate would let a game
    /// with one shot count as much as a game with twenty. Null without an attempt.
    /// </summary>
    public static decimal? TrueShooting(int points, int fieldGoalsAttempted, int freeThrowsAttempted) =>
        Rate(points, 2 * (fieldGoalsAttempted + 0.44m * freeThrowsAttempted));

    /// <summary>Null without an attempt.</summary>
    public static decimal? EffectiveFieldGoalPct(int fieldGoalsMade, int threePointersMade, int fieldGoalsAttempted) =>
        Rate(fieldGoalsMade + 0.5m * threePointersMade, fieldGoalsAttempted);

    private static decimal? Rate(decimal made, decimal attempts) => attempts == 0 ? null : made / attempts;

    public static int CurrentSeasonYear() => NbaCalendar.CurrentSeason();
    public static DateOnly TodayEastern() => NbaCalendar.Today();

    // Game.Date is midnight UTC of the NBA's calendar date, so it must never be shifted to a local zone.
    public static string Day(DateTime date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);
    public static string Day(DateOnly date) => date.ToString(DateFormat, CultureInfo.InvariantCulture);
    public static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    public static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
    public static decimal? Average(int total, int games) => games == 0 ? null : Round((decimal)total / games);

    /// <summary>The games a saved scoreboard lists, or null when there is no readable list.</summary>
    public static List<ListedGame>? ListedGames(CachedScoreboard? scoreboard)
    {
        if (scoreboard == null) return null;
        try
        {
            return JsonSerializer.Deserialize<ScoreboardV2Response>(scoreboard.PayloadJson)?.Rows("GameHeader")?.Select(row =>
            {
                var text = row.Required("GAME_STATUS_TEXT").Trim();
                var postponed = ScoreboardStatus.CalledOff(text);
                // Until a game starts, the status is its tip time ("7:30 pm ET") or "TBD".
                var began = !postponed && text.Length > 0
                    && !text.EndsWith("ET", StringComparison.OrdinalIgnoreCase)
                    && !text.Equals("TBD", StringComparison.OrdinalIgnoreCase);
                return new ListedGame(row.Required("GAME_ID"), row.Id("HOME_TEAM_ID"), row.Id("VISITOR_TEAM_ID"), postponed, began);
            }).ToList();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    /// The team's last game before today. Every day after its last stored final needs a saved scoreboard,
    /// because a game on an unseen day would make the answer wrong. Null when a day is unseen, or when its
    /// scoreboard was saved before the team's game started and the game may have been called off.
    /// </summary>
    public static DateOnly? LastPlayed(int teamId, DateOnly lastStored, DateOnly today, IReadOnlyDictionary<DateOnly, List<ListedGame>> listings)
    {
        var last = lastStored;
        for (var day = lastStored.AddDays(1); day < today; day = day.AddDays(1))
        {
            if (!listings.TryGetValue(day, out var games)) return null;
            var own = games.Where(g => !g.Postponed && (g.HomeTeamId == teamId || g.VisitorTeamId == teamId)).ToList();
            if (own.Any(g => !g.Began)) return null;
            if (own.Count > 0) last = day;
        }
        return last;
    }

    /// <summary>Regular-season finals involving any of the teams, and the teams' own box score totals in them.</summary>
    public static async Task<(List<FinalScore> Games, List<BoxTotal> Totals)> SeasonAsync(
        AppDbContext db, IReadOnlyCollection<int> teamIds, int seasonYear, CancellationToken ct)
    {
        var games = await Finals(db)
            .Where(g => !g.Postseason && g.Season.Year == seasonYear
                && (teamIds.Contains(g.HomeTeamId) || teamIds.Contains(g.VisitorTeamId)))
            .Scores().ToListAsync(ct);
        var totals = await db.PlayerGameStats
            .Where(s => teamIds.Contains(s.TeamId) && s.Game.Status == "Final" && !s.Game.Postseason && s.Game.Season.Year == seasonYear)
            .GroupBy(s => new { s.GameId, s.TeamId })
            .Select(g => new { g.Key.GameId, g.Key.TeamId, Rebounds = g.Sum(s => s.Rebounds), Assists = g.Sum(s => s.Assists) })
            .ToListAsync(ct);
        return (games, totals.Select(t => new BoxTotal(t.GameId, t.TeamId, t.Rebounds, t.Assists)).ToList());
    }

    /// <summary>One team's averages over the games given. The other teams' games are ignored. LastPlayed is left to the caller.</summary>
    public static TeamSeasonAveragesDto AveragesFor(int teamId, IEnumerable<FinalScore> games, IEnumerable<BoxTotal> totals)
    {
        var own = games.Where(g => g.Involves(teamId)).ToList();
        var ids = own.Select(g => g.Id).ToHashSet();
        var wins = own.Count(g => g.Winner == teamId);
        // A game whose player rows never arrived says nothing about rebounds or assists.
        var box = totals.Where(t => t.TeamId == teamId && ids.Contains(t.GameId)).ToList();
        return new TeamSeasonAveragesDto
        {
            TeamId = teamId,
            GamesPlayed = own.Count,
            Wins = wins,
            Losses = own.Count - wins,
            Points = Average(own.Sum(g => g.For(teamId)), own.Count),
            Allowed = Average(own.Sum(g => g.Against(teamId)), own.Count),
            Rebounds = Average(box.Sum(b => b.Rebounds), box.Count),
            Assists = Average(box.Sum(b => b.Assists), box.Count),
            BoxScoreGames = box.Count,
            Through = own.Count == 0 ? null : Day(own.Max(g => g.Date)),
        };
    }

    /// <summary>
    /// Both teams' averages entering a game, home first. Null unless each team's stored finals match its
    /// record in the season's latest standings, and those standings are later than the game.
    /// </summary>
    public static async Task<List<TeamSeasonAveragesDto>?> PregameAsync(AppDbContext db, Game game, int seasonYear, CancellationToken ct)
    {
        int[] teamIds = [game.HomeTeamId, game.VisitorTeamId];
        var latest = await db.StandingsSnapshots.Where(s => s.SeasonId == game.SeasonId).MaxAsync(s => (DateTime?)s.SnapshotDate, ct);
        if (game.Postseason || latest == null || latest <= game.Date) return null;

        var records = await db.StandingsSnapshots.AsNoTracking()
            .Where(s => s.SeasonId == game.SeasonId && s.SnapshotDate == latest && teamIds.Contains(s.TeamId))
            .ToListAsync(ct);
        var (games, totals) = await SeasonAsync(db, teamIds, seasonYear, ct);
        var counted = games.Where(g => g.Date < latest).OrderBy(g => g.Date).ThenBy(g => g.Id).ToList();
        if (records.Count != 2 || records.Any(r => FormFor(r.TeamId, r.Wins, r.Losses, counted) == null)) return null;

        var earlier = games.Where(g => g.Date < game.Date).ToList();
        return teamIds.Select(teamId =>
        {
            var averages = AveragesFor(teamId, earlier, totals);
            if (averages.GamesPlayed == 0) return averages;
            var last = earlier.Where(g => g.Involves(teamId)).Max(g => g.Date);
            // The NBA Cup final, played in December since 2023, is not in the record and is not stored.
            var cupFinalPossible = seasonYear >= 2023 && game.Date.Month == 12 && last.AddDays(1) < game.Date;
            averages.LastPlayed = cupFinalPossible ? null : Day(last);
            return averages;
        }).ToList();
    }

    /// <summary>
    /// The last seven results, only when the stored finals add up to the official record exactly.
    /// A missing or extra game would shift the sequence, so any difference returns null.
    /// </summary>
    public static (List<string> LastSeven, string Through)? FormFor(int teamId, int wins, int losses, IReadOnlyList<FinalScore> oldestFirst)
    {
        var played = oldestFirst.Where(g => g.Involves(teamId)).ToList();
        var won = played.Select(g => g.Winner == teamId).ToList();
        if (played.Count == 0 || played.Count != wins + losses || won.Count(w => w) != wins) return null;
        return (won.TakeLast(7).Select(w => w ? "W" : "L").ToList(), Day(played[^1].Date));
    }

    /// <summary>Maps finals in the order given, adding overtimes from stored player minutes.</summary>
    public static async Task<List<GameResultDto>> ToResultsAsync(AppDbContext db, IReadOnlyCollection<FinalScore> games, CancellationToken ct)
    {
        var ids = games.Select(g => g.Id).ToList();
        var lines = await db.PlayerGameStats
            .Where(s => ids.Contains(s.GameId))
            .Select(s => new { s.GameId, s.TeamId, s.Minutes })
            .ToListAsync(ct);
        var minutes = lines.GroupBy(s => (s.GameId, s.TeamId)).ToDictionary(g => g.Key, g => g.Sum(s => s.Minutes));

        return games.Select(g => new GameResultDto
        {
            Id = g.Id,
            GameDate = Day(g.Date),
            HomeTeamId = g.HomeTeamId,
            VisitorTeamId = g.VisitorTeamId,
            HomeScore = g.HomeScore,
            VisitorScore = g.VisitorScore,
            Overtimes = Overtimes(minutes.GetValueOrDefault((g.Id, g.HomeTeamId)), minutes.GetValueOrDefault((g.Id, g.VisitorTeamId))),
        }).ToList();
    }

    /// <inheritdoc cref="TeamMinutes.Overtimes"/>
    public static int? Overtimes(decimal homeMinutes, decimal visitorMinutes) => TeamMinutes.Overtimes(homeMinutes, visitorMinutes);
}
