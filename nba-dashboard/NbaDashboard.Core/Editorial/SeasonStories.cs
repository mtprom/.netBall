using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// Finds one night's season stories in stored box scores.
//
// Stored box scores cannot vouch for themselves: a stored team score is the sum of the stored
// player rows, a missed scoreless game can fake a slump, and later scoring corrections are never
// saved. So a player gets a season story only when every stored game matches the provider's
// season log, with the same games, team and points. A mismatch withholds that player alone.
public static class SeasonStories
{
    public static SeasonPicks Select(DateOnly date, IEnumerable<PlayerLine> season, IEnumerable<Game> stored) =>
        SeasonPicks.From(Find(date, season, stored));

    // A high says little about a career until there are about as many games as one season holds.
    public const int CareerGames = 82;

    // One player's career high, or null. The log must hold every game he ever played, whole, and stored
    // must hold his box score in each. Regular season only, so the words have to say so.
    public static SeasonStory? CareerHigh(DateOnly date, int player, IEnumerable<PlayerLine> log, IEnumerable<Game> stored) =>
        Find(date, log, stored).SingleOrDefault(s => s.Angle == SeasonAngle.High && s.Featured.PlayerId == player
            && s.Window.Baseline.Count >= CareerGames) is { } high ? high with { Angle = SeasonAngle.Career } : null;

    // Whether one stored game has the same players, teams and points as the log, and adds up to its score.
    public static bool Proven(Game game, IEnumerable<PlayerLine> log) =>
        Matches(log.Where(l => l.GameId == game.Id).ToArray(), Boxes(game).ToArray()) &&
        StoryArticle.Points(game, game.HomeTeamId) == game.HomeScore && StoryArticle.Points(game, game.VisitorTeamId) == game.VisitorScore;

    public static IReadOnlySet<(string GameId, int TeamId)> Disputed(DateOnly date, IEnumerable<PlayerLine> season, IEnumerable<Game> stored)
    {
        var lines = season.Where(l => l.Date == date).ToLookup(l => (l.GameId, l.TeamId));
        return stored.Where(g => Day(g) == date).SelectMany(g => new[] { (Game: g, Team: g.HomeTeamId), (Game: g, Team: g.VisitorTeamId) })
            .Where(x => !Matches(lines[(x.Game.Id, x.Team)].ToArray(), Boxes(x.Game).Where(b => b.Line.TeamId == x.Team).ToArray()))
            .Select(x => (x.Game.Id, x.Team)).ToHashSet();
    }

    public static IEnumerable<SeasonStory> Find(DateOnly date, IEnumerable<PlayerLine> season, IEnumerable<Game> stored)
    {
        var log = season.Where(l => l.Date <= date).ToArray();
        var games = stored.ToDictionary(g => g.Id);
        var lines = log.ToLookup(l => l.PlayerId);
        var boxes = games.Values.Where(g => Day(g) <= date).SelectMany(Boxes).ToLookup(b => b.Line.PlayerId);
        var results = Results(log).ToLookup(r => (r.Line.GameId, r.Line.TeamId));

        foreach (var line in log.Where(l => l.Date == date))
        {
            var box = boxes[line.PlayerId].ToArray();
            if (!Matches(lines[line.PlayerId].ToArray(), box) ||
                ScoringWindow.Measure(lines[line.PlayerId], line.GameId) is not { } window ||
                results[(line.GameId, line.TeamId)].Select(r => r.Result).SingleOrDefault() is not { } result)
                continue;

            // A career log holds earlier seasons too. The first five digits of a game ID name its season.
            var before = results.Where(r => r.Key.TeamId == result.OpponentId && r.Key.GameId[..5] == line.GameId[..5])
                .SelectMany(r => r).Where(r => r.Line.Date < date).ToArray();
            decimal? form = before.Length == 0 ? null : (decimal)before.Count(r => r.Result.Won) / before.Length;
            var history = History(window);
            SeasonStory Tell(SeasonAngle angle, ScoringRun? run = null) => new(angle, window, result, form, run, history);

            if (window.IsHigh) yield return Tell(SeasonAngle.High);
            else if (window.IsVolume) yield return Tell(SeasonAngle.Volume);
            // Leaving early with an injury is not a slump.
            if (window.IsSlump && box.Single(b => b.Line == line).Minutes >= 20) yield return Tell(SeasonAngle.Slump);
            if (window.Run() is { } streak) yield return Tell(SeasonAngle.Streak, streak);
        }

        SeasonGame[] History(ScoringWindow window)
        {
            var rows = window.Baseline.Append(window.Featured).Select(line =>
            {
                var game = games[line.GameId];
                var home = game.HomeTeamId == line.TeamId;
                var opponent = (home ? game.VisitorTeam : game.HomeTeam)?.Abbreviation;
                return results[(line.GameId, line.TeamId)].Select(r => r.Result).SingleOrDefault() is { } result && !string.IsNullOrWhiteSpace(opponent)
                    ? new SeasonGame(line.Date, home, opponent, line.Points, result.Points, result.OpponentPoints) : null;
            }).ToArray();
            return rows.Contains(null) ? [] : rows!;
        }
    }

    private static IEnumerable<(PlayerLine Line, decimal Minutes)> Boxes(Game g) =>
        g.PlayerGameStats.Select(p => (new PlayerLine(g.Id, Day(g), p.TeamId, p.PlayerId, p.Points), p.Minutes));

    // The box score also lists players who never entered, with no minutes and no points. The log
    // settles who played, including anyone on court for less than a second.
    private static bool Matches(PlayerLine[] games, (PlayerLine Line, decimal Minutes)[] boxes) =>
        games.Distinct().Count() == games.Length && boxes.DistinctBy(b => (b.Line.GameId, b.Line.PlayerId)).Count() == boxes.Length &&
        games.All(g => boxes.Any(b => b.Line == g)) &&
        boxes.All(b => (b.Minutes == 0 && b.Line.Points == 0) || games.Contains(b.Line));

    // Each team's result in every game of the log. Line names the game, date and team.
    internal static IEnumerable<(PlayerLine Line, TeamResult Result)> Results(IEnumerable<PlayerLine> log) =>
        log.GroupBy(l => (l.GameId, l.Date)).SelectMany(game =>
        {
            var teams = game.GroupBy(l => l.TeamId).Select(t => (Line: t.First(), Points: t.Sum(l => l.Points))).ToArray();
            return teams is [var a, var b]
                ? new[] { (a.Line, new TeamResult(a.Points, b.Line.TeamId, b.Points)), (b.Line, new TeamResult(b.Points, a.Line.TeamId, a.Points)) } : [];
        });

    internal static DateOnly Day(Game game) => DateOnly.FromDateTime(game.Date);
}
