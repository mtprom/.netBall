using System.Globalization;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// The words and table behind one headline. Every sentence restates a stored box score or a claim
// already proven against the season log. Game is null when stored minutes cannot prove its length.
public sealed record StoryArticle(string Place, string Summary, string[] Body, GameResult? Game,
    StoryEvidence Evidence, bool SeasonChecked)
{
    // A big game or a one-point win, told from that game's box score alone.
    public static StoryArticle FromBox(Game game, PlayerGameStats? player)
    {
        var home = Points(game, game.HomeTeamId) > Points(game, game.VisitorTeamId);
        var (winner, loser) = home ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var (won, lost) = home ? (game.HomeTeamId, game.VisitorTeamId) : (game.VisitorTeamId, game.HomeTeamId);
        var final = Final(game);
        var length = final?.Overtimes switch { null or 0 => "", 1 => " in overtime", var n => $" in {n} overtimes" };
        var outcome = $"{Label(winner, loser)} beat {Label(loser, winner)} {Points(game, won)}–{Points(game, lost)}{length}.";
        if (player == null)
            return new(winner.City, outcome, Lines(Leaders(game, won), Leaders(game, lost)), final,
                new("Final score", "Each total is the sum of that team’s box score.", ["Team", "PTS"],
                    [[Label(winner, loser), Points(game, won)], [Label(loser, winner), Points(game, lost)]], 1), false);

        var (team, other) = player.TeamId == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var total = Points(game, player.TeamId);
        var label = Label(team, other);
        object[][] scorers = game.PlayerGameStats.Where(p => p.TeamId == player.TeamId && p.Points > 0)
            .OrderByDescending(p => p.Points).ThenBy(p => p.PlayerId)
            .Select(p => new object[] { Name(p) is { Length: > 0 } name ? name : "Name not stored", p.Points }).Append(["Team total", total]).ToArray();
        return new(team.City,
            $"{outcome} {Name(player)} scored {player.Points} {(player.Points == 1 ? "point" : "points")} for {label}, and the rest of the team combined for {total - player.Points}.",
            Lines(Leaders(game, player.TeamId == won ? lost : won)), final,
            new($"{label} scoring", $"Every {label} player who scored on {Day(DateOnly.FromDateTime(game.Date))}.",
                ["Player", "PTS"], scorers, 1), false);
    }

    public static StoryArticle FromSeason(Game game, PlayerGameStats player, SeasonClaim claim, int position)
    {
        var plain = FromBox(game, player);
        var (team, other) = player.TeamId == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var names = new GameNames(game.Id, player.PlayerId, Name(player), player.TeamId, Label(team, other),
            player.TeamId == game.HomeTeamId ? game.VisitorTeamId : game.HomeTeamId, Label(other, team));
        // Neighboring stories alternate which sentence comes first.
        var copy = ScoringCopy.Draft($"scoring:{game.Id}:{player.PlayerId}", claim, names, (uint)position % 2, null, []);
        return plain with
        {
            Summary = copy?.Brief ?? plain.Summary, Body = copy?.Expanded is { } more ? [more] : plain.Body,
            Evidence = Table(Name(player), claim) ?? plain.Evidence, SeasonChecked = true
        };
    }

    private static StoryEvidence? Table(string name, SeasonClaim claim)
    {
        // Without every opponent's label, show the box score instead of a table with holes.
        if (claim.Games.Count != claim.Window.Baseline.Count + 1) return null;
        var latest = claim.Games.OrderByDescending(g => g.Date).ToArray();
        var night = claim.Featured;
        var games = $"{latest.Length} regular-season games through {Day(night.Date)}.";
        var (title, sample, rows) = claim.Angle switch
        {
            SeasonAngle.Slump => ($"{name}’s latest games",
                string.Create(CultureInfo.InvariantCulture, $"The latest {Math.Min(6, latest.Length)} of {games} The average was {claim.Window.PregameAverage:0.0} before this one."),
                latest.Take(6)),
            SeasonAngle.Streak => ($"Every game in {name}’s run", $"Latest first, from {games}",
                latest.TakeWhile(g => g.Points >= claim.Run!.Recent.Min(r => r.Points))),
            _ => ($"{name}’s best scoring games this season", $"From {games}",
                latest.OrderByDescending(g => g.Points).Take(5).Union(latest.Take(1)))
        };
        return new(title, sample, ["Date", "Opp.", "PTS", "Result"], rows.Select(g => new object[]
        {
            g.Date.ToString("MMM d", CultureInfo.InvariantCulture), g.Home ? g.Opponent : $"at {g.Opponent}", g.Points,
            $"{(g.TeamPoints > g.OpponentPoints ? "W" : "L")} {g.TeamPoints}–{g.OpponentPoints}"
        }).ToArray(), 2);
    }

    // Two teams can share a city, and both Los Angeles teams always need their full name.
    private static string Label(Team team, Team other) =>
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

    internal static string Name(PlayerGameStats p) => $"{p.Player.FirstName} {p.Player.LastName}".Trim();
    internal static int Points(Game game, int team) => game.PlayerGameStats.Where(p => p.TeamId == team).Sum(p => p.Points);
    private static decimal Minutes(Game game, int team) => game.PlayerGameStats.Where(p => p.TeamId == team).Sum(p => p.Minutes);
    private static string Day(DateOnly day) => day.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
}
