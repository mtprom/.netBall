using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

public enum SeasonAngle { High, Volume, Slump, Streak }

// One line of the provider's season player log. It lists only players who entered the game.
public sealed record PlayerLine(string GameId, DateOnly Date, int TeamId, int PlayerId, int Points);

public sealed record SeasonClaim(SeasonAngle Angle, ScoringWindow Window, ScoringContext Context, ScoringRun? Run = null)
    : IScoringClaim
{
    // Every appearance through the featured game, for the evidence table. Empty when a game's
    // teams have no stored label.
    public IReadOnlyList<SeasonGame> Games { get; init; } = [];
    public ScoringRow Featured => Window.Featured;
    public string ClaimKey => $"season-{Angle}:v1";
}

public sealed record SeasonGame(DateOnly Date, bool Home, string Opponent, int Points, int TeamPoints, int OpponentPoints);

// Ranks one night against the same regular season, using stored box scores.
//
// Stored box scores cannot vouch for themselves: a stored team score is the sum of the stored
// player rows, a missed scoreless game can fake a slump, and later scoring corrections are never
// saved. So a player gets a season story only when every stored game matches the provider's
// season log, with the same games, team and points. A mismatch withholds that player alone.
public static class SeasonStories
{
    public static ScoringSelection Select(DateOnly date, IEnumerable<PlayerLine> season, IEnumerable<Game> stored)
    {
        var log = season.Where(l => l.Date <= date).ToArray();
        stored = stored.ToArray();
        var games = stored.ToDictionary(g => g.Id);
        var lines = log.ToLookup(l => l.PlayerId);
        var boxes = stored.Where(g => Day(g) <= date)
            .SelectMany(g => g.PlayerGameStats, (g, p) => (Line: new PlayerLine(g.Id, Day(g), p.TeamId, p.PlayerId, p.Points),
                p.Minutes)).ToLookup(b => b.Line.PlayerId);
        var results = Results(log);

        var claims = new List<SeasonClaim>();
        foreach (var line in log.Where(l => l.Date == date))
        {
            var played = lines[line.PlayerId].ToArray();
            var box = boxes[line.PlayerId].ToArray();
            if (!Matches(played, box) ||
                ScoringWindow.Measure(played.Select(Row), line.GameId) is not { } window ||
                results.SingleOrDefault(r => r.GameId == line.GameId && r.TeamId == line.TeamId) is not { } result)
                continue;
            var context = new ScoringContext(result,
                results.Where(r => r.TeamId == result.OpponentId && r.Date < date).ToArray());

            if (window.Breakout() is not null) claims.Add(new(SeasonAngle.High, window, context));
            else if (window.QualifiesForVolume) claims.Add(new(SeasonAngle.Volume, window, context));
            // Leaving early with an injury is not a slump.
            if (window.QualifiesForDrop && box.Single(b => b.Line == line).Minutes >= 20) claims.Add(new(SeasonAngle.Slump, window, context));
            if (window.Run() is { } run) claims.Add(new(SeasonAngle.Streak, window, context, run));
        }
        return ScoringSelection.Select(claims.Select(c => c with { Games = History(c) }));

        SeasonGame[] History(SeasonClaim claim)
        {
            var rows = claim.Window.Baseline.Append(claim.Featured).Select(r =>
            {
                var game = games[r.GameId];
                var home = game.HomeTeamId == r.TeamId;
                var opponent = (home ? game.VisitorTeam : game.HomeTeam)?.Abbreviation;
                return results.SingleOrDefault(x => x.GameId == r.GameId && x.TeamId == r.TeamId) is { } result &&
                    !string.IsNullOrWhiteSpace(opponent)
                    ? new SeasonGame(r.Date, home, opponent, r.Points!.Value, result.Points, result.OpponentPoints) : null;
            }).OfType<SeasonGame>().ToArray();
            return rows.Length == claim.Window.Baseline.Count + 1 ? rows : [];
        }
    }

    // The box score also lists players who never entered, with no minutes and no points. The log
    // settles who played, including anyone on court for less than a second.
    private static bool Matches(PlayerLine[] games, (PlayerLine Line, decimal Minutes)[] boxes) =>
        games.Distinct().Count() == games.Length && boxes.DistinctBy(b => b.Line.GameId).Count() == boxes.Length &&
        games.All(g => boxes.Any(b => b.Line == g)) &&
        boxes.All(b => (b.Minutes == 0 && b.Line.Points == 0) || games.Contains(b.Line));

    // Team scores for the ranking's context. The slate check compares tonight's with the scoreboard.
    private static ScoringResult[] Results(IEnumerable<PlayerLine> log) =>
        log.GroupBy(l => (l.GameId, l.Date)).SelectMany(game =>
        {
            var teams = game.GroupBy(l => l.TeamId).Select(t => (Id: t.Key, Points: t.Sum(l => l.Points))).ToArray();
            if (teams.Length != 2) return [];
            return new[] { (Own: teams[0], Other: teams[1]), (Own: teams[1], Other: teams[0]) }.Select(t =>
                new ScoringResult(game.Key.GameId, game.Key.Date, t.Own.Id, t.Own.Points, t.Other.Id, t.Other.Points, game.Key.GameId));
        }).ToArray();

    private static ScoringRow Row(PlayerLine l) => new(l.GameId, l.Date, l.TeamId, l.PlayerId, l.Points, l.GameId);
    private static DateOnly Day(Game game) => DateOnly.FromDateTime(game.Date);
}
