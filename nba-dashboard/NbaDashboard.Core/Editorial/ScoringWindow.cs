namespace NbaDashboard.Core.Editorial;

// The rest of a box score line, for stories about more than points, rebounds and assists.
public sealed record BoxDetail(int Steals, int Blocks, int Made, int Attempts, int Threes, int FreeThrows, int PlusMinus);

// One line of the provider's season player log. It lists only players who entered the game.
// Rebounds and assists are null in logs kept by an earlier release. Detail is kept for the current season only.
public sealed record PlayerLine(string GameId, DateOnly Date, int TeamId, int PlayerId, int Points,
    int? Rebounds = null, int? Assists = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] BoxDetail? Detail = null)
{
    // Season stories make claims about points alone, so a later rebound correction must not undo them.
    // LastTime and NightFacts compare the others themselves.
    public bool Equals(PlayerLine? other) => other is not null &&
        (GameId, Date, TeamId, PlayerId, Points) == (other.GameId, other.Date, other.TeamId, other.PlayerId, other.Points);
    public override int GetHashCode() => HashCode.Combine(GameId, Date, TeamId, PlayerId, Points);
}

// Three big games in a row, against everything before them.
public sealed record ScoringRun(IReadOnlyList<PlayerLine> Earlier, IReadOnlyList<PlayerLine> Recent)
{
    public decimal EarlierAverage => Earlier.Average(g => (decimal)g.Points);
    public decimal RecentAverage => Recent.Average(g => (decimal)g.Points);
    public int Floor => Recent.Min(g => g.Points);
}

// One player's season through tonight, and the thresholds that make tonight a story.
public sealed record ScoringWindow(PlayerLine Featured, IReadOnlyList<PlayerLine> Baseline)
{
    private const int MinimumAppearances = 5;
    private const int RunLength = 3;

    public int PriorHigh => Baseline.Max(g => g.Points);
    public decimal Average => Baseline.Average(g => (decimal)g.Points);
    public decimal Median
    {
        get
        {
            var points = Baseline.Select(g => (decimal)g.Points).Order().ToArray();
            return (points[(points.Length - 1) / 2] + points[points.Length / 2]) / 2;
        }
    }

    public bool IsHigh => Featured.Points >= 20 && Featured.Points > PriorHigh;
    public bool IsVolume => Featured.Points >= 50;
    // Far below the average in points and in proportion. The median keeps one huge game from
    // making an ordinary night look like a slump.
    public bool IsSlump => Average - Featured.Points >= 15 && Featured.Points * 2m <= Average && Median - Featured.Points >= 10;

    public ScoringRun? Run()
    {
        var split = Baseline.Count - (RunLength - 1);
        if (split < MinimumAppearances || Baseline[split - 1].Date == Baseline[split].Date) return null;
        var run = new ScoringRun(Baseline.Take(split).ToArray(), Baseline.Skip(split).Append(Featured).ToArray());
        // Every game must clear both floors. A single spike cannot carry the run.
        return run.Floor >= 20 && run.Floor >= run.EarlierAverage + 10 ? run : null;
    }

    // Null when there are too few earlier games, or two games on the same date that nothing can order.
    public static ScoringWindow? Measure(IEnumerable<PlayerLine> season, string gameId)
    {
        var games = season.OrderBy(g => g.Date).ThenBy(g => g.GameId, StringComparer.Ordinal).ToArray();
        if (games.SingleOrDefault(g => g.GameId == gameId) is not { } featured ||
            games.Any(g => g.Date == featured.Date && g != featured)) return null;
        var baseline = games.Where(g => g.Date < featured.Date).ToArray();
        return baseline.Length < MinimumAppearances ? null : new(featured, baseline);
    }
}
