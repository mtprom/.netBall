namespace NbaDashboard.Core.Editorial;

// In a verified points window only DNPs have null points.
public sealed record ScoringRow(string GameId, DateOnly Date, int TeamId, int PlayerId,
    int? Points, string SourceRow);

public record ScoringWindow(ScoringRow Featured, IReadOnlyList<ScoringRow> Baseline,
    IReadOnlyList<ScoringRow> DidNotPlay, int PriorHigh, IReadOnlyList<ScoringRow> PriorLeaders)
{
    public decimal PregameAverage => Baseline.Average(row => (decimal)row.Points!.Value);
    private const int MinimumAppearances = 5;

    // Discovery defaults only. A qualifying fact carries no publication priority.
    public ScoringBreakout? Breakout() =>
        Featured.Points >= 20 && Featured.Points > PriorHigh
            ? new(Featured, Baseline, DidNotPlay, PriorHigh, PriorLeaders) : null;

    public bool QualifiesForVolume => Featured.Points >= 50;

    public decimal PregameMedian
    {
        get
        {
            var points = Baseline.Select(row => (decimal)row.Points!.Value).Order().ToArray();
            return (points[(points.Length - 1) / 2] + points[points.Length / 2]) / 2;
        }
    }

    // Require a substantial gap in both points and proportion. A single outlier
    // can raise the mean without changing the player's typical score.
    public bool QualifiesForDrop => Featured.Points is int points &&
        PregameAverage - points >= 15 && points * 2m <= PregameAverage && PregameMedian - points >= 10;

    // Caller supplies one player's complete competition window through the featured date.
    public static ScoringWindow? Measure(IEnumerable<ScoringRow> verifiedRows, string featuredGameId)
    {
        var rows = verifiedRows.OrderBy(row => row.Date).ThenBy(row => row.GameId, StringComparer.Ordinal).ToArray();
        var featured = rows.SingleOrDefault(row => row.GameId == featuredGameId);
        if (featured?.Points is null) return null;

        // Provider dates cannot establish the order of two games on the same day.
        if (rows.Any(row => row.PlayerId != featured.PlayerId ||
            (row.Date == featured.Date && row.GameId != featuredGameId && row.Points.HasValue)))
            return null;

        var earlier = rows.Where(row => row.Date < featured.Date);
        var baseline = earlier.Where(row => row.Points.HasValue).ToArray();
        if (baseline.Length < MinimumAppearances) return null;
        var high = baseline.Max(row => row.Points!.Value);

        return new(featured, Array.AsReadOnly(baseline),
            Array.AsReadOnly(earlier.Where(row => !row.Points.HasValue).ToArray()), high,
            Array.AsReadOnly(baseline.Where(row => row.Points == high).ToArray()));
    }
}

public sealed record ScoringBreakout(ScoringRow Featured, IReadOnlyList<ScoringRow> Baseline,
    IReadOnlyList<ScoringRow> DidNotPlay, int PriorHigh, IReadOnlyList<ScoringRow> PriorLeaders)
    : ScoringWindow(Featured, Baseline, DidNotPlay, PriorHigh, PriorLeaders)
{
    public string RuleVersion => "scoring-breakout:v1";

    public static ScoringBreakout? Compare(IEnumerable<ScoringRow> verifiedRows, string featuredGameId) =>
        ScoringWindow.Measure(verifiedRows, featuredGameId)?.Breakout();
}
