namespace NbaDashboard.Core.Editorial;

// Ties between two angles on one performance go to the first listed.
public enum SeasonAngle { Career, High, Slump, Streak, Volume }

public sealed record TeamResult(int Points, int OpponentId, int OpponentPoints)
{
    public bool Won => Points > OpponentPoints;
}

public sealed record SeasonGame(DateOnly Date, bool Home, string Opponent, int Points, int TeamPoints, int OpponentPoints);

// One player's night compared with the same regular season, or for Career with every one he played. OpponentWins is the opponent's share of
// wins this season before tonight, or null in its first game. Games is every appearance through
// tonight for the evidence table, or empty when a team has no stored label.
public sealed record SeasonStory(SeasonAngle Angle, ScoringWindow Window, TeamResult Result,
    decimal? OpponentWins, ScoringRun? Run, IReadOnlyList<SeasonGame> Games)
{
    public PlayerLine Featured => Window.Featured;

    // What the same night scored as another story. A career high is never worth less than the season high it replaces.
    public decimal AtLeast { get; init; }
    public decimal Score => Math.Max(AtLeast, OwnScore);

    // From 0 to 100. Each part is on the same scale.
    private decimal OwnScore
    {
        get
        {
            var (rarity, departure, magnitude, record, narrative) = Angle switch
            {
                SeasonAngle.Career or SeasonAngle.High or SeasonAngle.Volume => BigGame(),
                SeasonAngle.Slump => Slump(),
                SeasonAngle.Streak => Streak(Run!),
                _ => throw new ArgumentOutOfRangeException(nameof(Angle), Angle, null)
            };
            return .25m * rarity + .25m * departure + .15m * magnitude + .15m * Stakes + .10m * record + .10m * narrative;
        }
    }

    // A close game, a win, and up to five points either way for the opponent's record.
    private decimal Stakes => 40m + 2m * Math.Max(0, 20 - Math.Abs(Result.Points - Result.OpponentPoints)) +
        (Result.Won ? 10 : 0) + (OpponentWins is { } wins ? 10m * wins - 5m : 0m);

    private int Points => Featured.Points;

    // Share of earlier games that pass, from 0 to 100.
    private static decimal Share(IReadOnlyList<PlayerLine> games, Func<PlayerLine, bool> pass) => 100m * games.Count(pass) / games.Count;
    private static decimal Record(int points, int previous) => points > previous ? 100 : points == previous ? 50 : 0;

    private (decimal, decimal, decimal, decimal, decimal) BigGame() => (
        // How rarely he reaches 30, 40 or 50. Nothing in a career came close enough to count against its high.
        Angle == SeasonAngle.Career ? 100 : Share(Window.Baseline, g => g.Points < Points / 10 * 10),
        Math.Clamp((Points - Window.Average) * 100m / 30, 0, 100),
        Math.Min(100m, Points * 100m / 60),
        Record(Points, Window.PriorHigh),
        Math.Min(100m, 200m * Points / Result.Points)); // half the team's points is full marks

    private (decimal, decimal, decimal, decimal, decimal) Slump() => (
        Share(Window.Baseline, g => g.Points > Points),
        Math.Min(100m, (Window.Average - Points) * 100m / 30),
        Math.Min(100m, (Window.Median - Points) * 100m / 30),
        Record(-Points, -Window.Baseline.Min(g => g.Points)),
        (Window.Average - Points) * 100m / Window.Average);

    private static (decimal, decimal, decimal, decimal, decimal) Streak(ScoringRun run) => (
        Share(run.Earlier, g => g.Points < run.Floor),
        Math.Min(100m, (run.RecentAverage - run.EarlierAverage) * 100m / 30),
        Math.Min(100m, run.RecentAverage * 100m / 60),
        Share(run.Recent, g => g.Points > run.Earlier.Max(e => e.Points)),
        100m * run.Floor / run.RecentAverage); // steady beats one spike
}

// The season stories strong enough to print, best first. Only one from LeadScore up can lead.
public sealed record SeasonPicks(SeasonStory? Lead, IReadOnlyList<SeasonStory> Briefs)
{
    // Every printable story, for the full list and the team editions.
    internal IReadOnlyList<SeasonStory> Ranked { get; init; } = [];

    // What the other kinds of story are checked against, or null to leave them out.
    public NightFacts? Facts { get; init; }

    // Teams whose points last night differ between the box score and the season log. Nobody knows
    // which is right, so no single-game claim about one of their players may print either.
    public IReadOnlySet<(string GameId, int TeamId)> Disputed { get; init; } = new HashSet<(string, int)>();

    // The same doubts without the season stories, for the list an editor saw before they arrived.
    public SeasonPicks WithoutStories() => new(null, []) { Disputed = Disputed };

    // What an earlier run may have had when one of the optional checks failed, fullest first.
    public IEnumerable<SeasonPicks> Lesser() => [this with { Facts = Facts?.WithoutPast() }, this with { Facts = null }, WithoutStories()];

    private const decimal LeadScore = 75m;
    internal const decimal PrintScore = 50m;

    public static SeasonPicks From(IEnumerable<SeasonStory> stories)
    {
        var ranked = stories.GroupBy(s => (s.Featured.GameId, s.Featured.PlayerId))
            // A career high is the whole story of a performance, whatever else it was.
            .Select(angles => angles.FirstOrDefault(s => s.Angle == SeasonAngle.Career) is { } career
                ? career with { AtLeast = angles.Max(s => s.Score) } : angles.OrderBy(s => s.Angle).MaxBy(s => s.Score)!)
            .Where(s => s.Score >= PrintScore)
            .OrderByDescending(s => s.Score).ThenByDescending(s => s.Window.Baseline.Count)
            .ThenBy(s => $"{s.Featured.GameId}:{s.Featured.PlayerId}", StringComparer.Ordinal).ToArray();
        return Pick(ranked);
    }

    private static SeasonPicks Pick(SeasonStory[] ranked)
    {
        var lead = ranked.FirstOrDefault(s => s.Score >= LeadScore);
        return new(lead, ranked.Where(s => s != lead).Take(2).ToArray()) { Ranked = ranked };
    }
}
