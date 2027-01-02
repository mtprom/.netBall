using System.Globalization;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// The words and table behind one headline. Every sentence restates a stored box score or a claim
// already proven against the season log. Game is null when stored minutes cannot prove its length.
public sealed record StoryArticle(string Place, string Summary, string[] Body, GameResult? Game,
    StoryEvidence Evidence, bool SeasonChecked)
{
    // A big game or a one-point win, told from that game's box score alone. Nothing names a scorer for a
    // team whose points the season log disputes.
    public static StoryArticle FromBox(Game game, PlayerGameStats? player, IReadOnlySet<(string GameId, int TeamId)>? disputed = null)
    {
        bool Doubt(int team) => disputed?.Contains((game.Id, team)) == true;
        string? Leading(int team) => Doubt(team) ? null : Leaders(game, team);
        var home = Points(game, game.HomeTeamId) > Points(game, game.VisitorTeamId);
        var (winner, loser) = home ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var (won, lost) = home ? (game.HomeTeamId, game.VisitorTeamId) : (game.VisitorTeamId, game.HomeTeamId);
        var final = Final(game);
        var length = final?.Overtimes switch { null or 0 => "", 1 => " in overtime", var n => $" in {n} overtimes" };
        var outcome = $"{Label(winner, loser)} beat {Label(loser, winner)} {Points(game, won)}–{Points(game, lost)}{length}.";
        var scores = new StoryEvidence("Final score", "Each total is the sum of that team’s box score.", ["Team", "PTS"],
            [[Label(winner, loser), Points(game, won)], [Label(loser, winner), Points(game, lost)]], 1);
        if (player == null) return new(winner.City, outcome, Lines(Leading(won), Leading(lost)), final, scores, false);

        var (team, other) = player.TeamId == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var total = Points(game, player.TeamId);
        var label = Label(team, other);
        object[][] scorers = game.PlayerGameStats.Where(p => p.TeamId == player.TeamId && p.Points > 0)
            .OrderByDescending(p => p.Points).ThenBy(p => p.PlayerId)
            .Select(p => new object[] { Name(p) is { Length: > 0 } name ? name : "Name not stored", p.Points }).Append(["Team total", total]).ToArray();
        return new(team.City,
            $"{outcome} {Name(player)} scored {player.Points} {(player.Points == 1 ? "point" : "points")} for {label}, and the rest of the team combined for {total - player.Points}.",
            Lines(Leading(player.TeamId == won ? lost : won)), final,
            Doubt(player.TeamId) ? scores : new($"{label} scoring", $"Every {label} player who scored on {Day(DateOnly.FromDateTime(game.Date))}.",
                ["Player", "PTS"], scorers, 1), false);
    }

    public static StoryArticle FromSeason(Game game, PlayerGameStats player, SeasonStory season, int position,
        IReadOnlySet<(string GameId, int TeamId)>? disputed = null)
    {
        var plain = FromBox(game, player, disputed);
        var (team, other) = player.TeamId == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var (name, opponent, result, window) = (Name(player), Label(other, team), season.Result, season.Window);
        var count = window.Baseline.Count;
        var outcome = $"{Label(team, other)} {(result.Won ? "beat" : "lost to")} {opponent} " +
            $"{Math.Max(result.Points, result.OpponentPoints)}–{Math.Min(result.Points, result.OpponentPoints)}.";
        var (comparison, detail) = season.Angle switch
        {
            SeasonAngle.Career => (
                $"The previous high was {Count(window.PriorHigh)}, first reached on {Day(window.Baseline.First(g => g.Points == window.PriorHigh).Date)}, in {count} regular-season games.",
                $"{name} averaged {Average(window.Average)} per game in those {count} appearances."),
            SeasonAngle.High or SeasonAngle.Volume => (
                $"In the previous {count} regular-season appearances, {name} topped out at {Count(window.PriorHigh)}.",
                $"{name} averaged {Average(window.Average)} per game across those {count} appearances."),
            SeasonAngle.Slump => (
                $"{name} averaged {Average(window.Average)} per game over the previous {count} regular-season appearances.",
                $"The median for those {count} appearances was {Average(window.Median)}."),
            SeasonAngle.Streak when season.Run is { } run => (
                $"{name} averaged {Average(run.RecentAverage)} over the last {run.Recent.Count} regular-season appearances, up from {Average(run.EarlierAverage)} over the preceding {run.Earlier.Count}.",
                $"{name} scored at least {Count(run.Floor)} in each of those {run.Recent.Count} appearances."),
            _ => throw new ArgumentOutOfRangeException(nameof(season))
        };
        return plain with
        {
            // Neighboring stories alternate which sentence comes first.
            Summary = position % 2 == 0 ? $"{outcome} {comparison}" : $"{comparison} {outcome}",
            Body = [$"{detail} The rest of the team combined for {Count(result.Points - player.Points)} against {opponent}."],
            Evidence = Table(name, season) ?? plain.Evidence, SeasonChecked = true
        };
    }

    private static string Count(int points) => points == 1 ? "1 point" : $"{points} points";
    private static string Average(decimal points) =>
        points.ToString("0.#", CultureInfo.InvariantCulture) is var text && text == "1" ? "1 point" : $"{text} points";

    private static StoryEvidence? Table(string name, SeasonStory season)
    {
        // Without every opponent's label, show the box score instead of a table with holes.
        if (season.Games.Count == 0) return null;
        var latest = season.Games.OrderByDescending(g => g.Date).ToArray();
        var games = $"{latest.Length} regular-season games through {Day(season.Featured.Date)}.";
        var (title, sample, rows) = season.Angle switch
        {
            SeasonAngle.Slump => ($"{name}’s latest games",
                string.Create(CultureInfo.InvariantCulture, $"The latest {Math.Min(6, latest.Length)} of {games} The average was {season.Window.Average:0.0} before this one."),
                latest.Take(6)),
            SeasonAngle.Streak => ($"Every game in {name}’s run", $"Latest first, from {games}",
                latest.TakeWhile(g => g.Points >= season.Run!.Floor)),
            SeasonAngle.Career => ($"{name}’s best regular-season scoring games", $"From {games}",
                latest.OrderByDescending(g => g.Points).Take(5)),
            SeasonAngle.High or SeasonAngle.Volume => ($"{name}’s best scoring games this season", $"From {games}",
                latest.OrderByDescending(g => g.Points).Take(5).Union(latest.Take(1))),
            _ => throw new ArgumentOutOfRangeException(nameof(season))
        };
        return new(title, sample, ["Date", "Opp.", "PTS", "Result"], rows.Select(g => new object[]
        {
            g.Date.ToString(season.Angle == SeasonAngle.Career ? "MMM d, yyyy" : "MMM d", CultureInfo.InvariantCulture), g.Home ? g.Opponent : $"at {g.Opponent}", g.Points,
            $"{(g.TeamPoints > g.OpponentPoints ? "W" : "L")} {g.TeamPoints}–{g.OpponentPoints}"
        }).ToArray(), 2);
    }

    // Two teams can share a city, and both Los Angeles teams always need their full name.
    internal static string Label(Team team, Team other) =>
        team.City.Trim() is "" or "LA" or "Los Angeles" || team.City == other.City
            ? $"{team.City} {team.Name}".Trim() is { Length: > 0 } full ? full : team.Abbreviation : team.City.Trim();

    private static string? Leaders(Game game, int team)
    {
        var rows = game.PlayerGameStats.Where(p => p.TeamId == team).ToArray();
        var best = rows.Where(p => p.Points == rows.Max(r => r.Points)).OrderBy(p => p.PlayerId).Select(Name).ToArray();
        var points = rows.Max(r => r.Points);
        var (own, other) = team == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        return best.Any(n => n.Length == 0) ? null : best.Length switch
        {
            1 => $"{best[0]} led {Label(own, other)} with {points} points.",
            2 => $"{best[0]} and {best[1]} led {Label(own, other)} with {points} points each.",
            _ => null
        };
    }

    private static string[] Lines(params string?[] lines) =>
        string.Join(" ", lines.Where(l => l != null)) is { Length: > 0 } text ? [text] : [];

    private static GameResult? Final(Game g) =>
        TeamMinutes.Overtimes(Minutes(g, g.HomeTeamId), Minutes(g, g.VisitorTeamId)) is { } overtimes
            ? new(g.Id, DateOnly.FromDateTime(g.Date), "Final", g.HomeTeamId, g.VisitorTeamId,
                Points(g, g.HomeTeamId), Points(g, g.VisitorTeamId), overtimes) : null;

    public static string Name(PlayerGameStats p) => $"{p.Player.FirstName} {p.Player.LastName}".Trim();
    internal static int Points(Game game, int team) => game.PlayerGameStats.Where(p => p.TeamId == team).Sum(p => p.Points);
    private static decimal Minutes(Game game, int team) => game.PlayerGameStats.Where(p => p.TeamId == team).Sum(p => p.Minutes);
    internal static string Day(DateOnly day) => day.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
}
