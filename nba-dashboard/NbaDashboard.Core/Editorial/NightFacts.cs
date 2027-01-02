using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// One team's result in one game, added up from the season log.
public sealed record TeamNight(string GameId, DateOnly Date, int Team, int Points, int Opponent, int OpponentPoints)
{
    public bool Won => Points > OpponentPoints;
    public int Margin => Points - OpponentPoints;
}

// What NightStories may compare last night with. Everything comes from the provider's season log and
// counts only where the stored games agree with it. A player or team with one mismatch is not proven,
// and a claim about the whole league needs the whole league to agree.
public sealed record NightFacts
{
    public required DateOnly Day { get; init; }
    public required ILookup<int, PlayerLine> Players { get; init; }
    public required ILookup<int, TeamNight> Teams { get; init; }
    public required IReadOnlyList<PlayerLine> Season { get; init; }
    public required DateOnly Opened { get; init; }
    public required bool LeagueProven { get; init; }
    public required IReadOnlyDictionary<int, string> Codes { get; init; }

    // Finished seasons, unbroken back from last season, that the caller has checked against stored games.
    public ILookup<int, PlayerLine> PastPlayers { get; init; } = Array.Empty<PlayerLine>().ToLookup(l => l.PlayerId);
    public ILookup<int, TeamNight> PastTeams { get; init; } = Array.Empty<TeamNight>().ToLookup(t => t.Team);

    public NightFacts WithoutPast() => this with { PastPlayers = Array.Empty<PlayerLine>().ToLookup(l => l.PlayerId), PastTeams = Array.Empty<TeamNight>().ToLookup(t => t.Team) };

    public static NightFacts From(DateOnly day, IEnumerable<PlayerLine> season, IEnumerable<Game> stored, IReadOnlyList<PlayerLine>? past = null)
    {
        var log = season.Where(l => l.Date <= day).ToArray();
        var games = stored.Where(g => SeasonStories.Day(g) <= day).ToArray();
        var boxes = games.SelectMany(g => g.PlayerGameStats.Select(p => (Game: g, Row: p))).ToLookup(x => x.Row.PlayerId);
        var players = log.GroupBy(l => l.PlayerId).Where(p => Agrees([.. p], [.. boxes[p.Key]])).ToArray();
        var results = Results(log).ToLookup(t => t.Team);
        var scores = games.SelectMany(Scores).ToLookup(t => t.Team);
        var teams = results.Where(t => t.ToHashSet().SetEquals(scores[t.Key])).ToArray();
        var logged = log.Select(l => l.PlayerId).ToHashSet();
        return new()
        {
            Day = day,
            Season = log,
            Opened = log.Length == 0 ? day : log.Min(l => l.Date),
            Players = players.SelectMany(p => p).OrderBy(l => l.Date).ToLookup(l => l.PlayerId),
            Teams = teams.SelectMany(t => t).OrderBy(t => t.Date).ToLookup(t => t.Team),
            // A stored player the log has never heard of would be a missing line, unless he never entered a game.
            LeagueProven = log.Length > 0 && players.Length == logged.Count && teams.Length == results.Count && scores.All(t => results.Contains(t.Key)) &&
                boxes.Where(b => !logged.Contains(b.Key)).All(b => b.All(x => x.Row.Minutes == 0 && x.Row.Points == 0)),
            Codes = games.SelectMany(g => new[] { g.HomeTeam, g.VisitorTeam }).OfType<Team>().Where(t => !string.IsNullOrWhiteSpace(t.Abbreviation))
                .DistinctBy(t => t.Id).ToDictionary(t => t.Id, t => t.Abbreviation),
            PastPlayers = (past ?? []).OrderBy(l => l.Date).ToLookup(l => l.PlayerId),
            PastTeams = Results(past ?? []).OrderBy(t => t.Date).ToLookup(t => t.Team),
        };
    }

    // Every result in a log. A game without exactly two teams is left out.
    public static IEnumerable<TeamNight> Results(IEnumerable<PlayerLine> log) => SeasonStories.Results(log)
        .Select(r => new TeamNight(r.Line.GameId, r.Line.Date, r.Line.TeamId, r.Result.Points, r.Result.OpponentId, r.Result.OpponentPoints));

    private static TeamNight[] Scores(Game g) =>
    [
        new(g.Id, SeasonStories.Day(g), g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore),
        new(g.Id, SeasonStories.Day(g), g.VisitorTeamId, g.VisitorScore, g.HomeTeamId, g.HomeScore)
    ];

    private static bool Agrees(PlayerLine[] log, (Game Game, PlayerGameStats Row)[] boxes)
    {
        var rows = boxes.ToLookup(b => b.Row.GameId);
        return log.DistinctBy(l => l.GameId).Count() == log.Length &&
            log.All(l => rows[l.GameId].ToArray() is [var box] && SeasonStories.Day(box.Game) == l.Date && Same(l, box.Row)) &&
            boxes.All(b => (b.Row.Minutes == 0 && b.Row.Points == 0) || log.Any(l => l.GameId == b.Row.GameId));
    }

    // Rebounds, assists and the rest may be missing from an older log. What is there has to match, except
    // plus-minus. The two sources often differ by a point there, and only the story that prints it has to care.
    public static bool Same(PlayerLine l, PlayerGameStats p) =>
        (l.TeamId, l.PlayerId, l.Points) == (p.TeamId, p.PlayerId, p.Points) &&
        (l.Rebounds ?? p.Rebounds, l.Assists ?? p.Assists) == (p.Rebounds, p.Assists) &&
        (l.Detail is null || l.Detail with { PlusMinus = p.PlusMinus } == new BoxDetail(p.Steals, p.Blocks, p.FieldGoalsMade, p.FieldGoalsAttempted, p.ThreePointersMade, p.FreeThrowsMade, p.PlusMinus));
}
