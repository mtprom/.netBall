namespace NbaDashboard.Core.Editorial;

public sealed record HistoricalPlayerAppearance(int PlayerId, HistoricalAppearance Appearance);

public enum HistoricalPointsStatus { IncompleteEvidence, Verified, ConflictingTotals, SourceSumMatches }

// Reconciles one team's rows for one game. The caller supplies the independent
// team score and the expected identities of players who appeared in that game.
public sealed record HistoricalPointsReconciliation(
    int TeamPoints, long? PlayerPoints, HistoricalPointsStatus Status)
{
    public static HistoricalPointsReconciliation Reconcile(int teamPoints,
        IEnumerable<int> expectedPlayingPlayerIds, IEnumerable<HistoricalPlayerAppearance> rows)
        => Compare(teamPoints, expectedPlayingPlayerIds ?? throw new ArgumentNullException(nameof(expectedPlayingPlayerIds)), rows);

    // An independent team score can corroborate a sum even when an independent
    // roster is unavailable. This cannot detect a missing scoreless player.
    public static HistoricalPointsReconciliation CompareSourceSum(int teamPoints,
        IEnumerable<HistoricalPlayerAppearance> rows) => Compare(teamPoints, null, rows);

    private static HistoricalPointsReconciliation Compare(int teamPoints,
        IEnumerable<int>? expectedPlayingPlayerIds, IEnumerable<HistoricalPlayerAppearance> rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(teamPoints);
        var incomplete = new HistoricalPointsReconciliation(teamPoints, null, HistoricalPointsStatus.IncompleteEvidence);
        var remaining = new HashSet<int>();
        foreach (var id in expectedPlayingPlayerIds ?? [])
        {
            if (id <= 0 || !remaining.Add(id)) return incomplete;
        }
        if (expectedPlayingPlayerIds != null && remaining.Count == 0) return incomplete;

        var seen = new HashSet<int>();
        long sum = 0;
        bool hasPlayer = false;
        foreach (var row in rows)
        {
            if (row.PlayerId <= 0 || !seen.Add(row.PlayerId)) return incomplete;
            if (row.Appearance is HistoricalAppearance.DidNotPlay) continue;
            if (row.Appearance is not HistoricalAppearance.Played played ||
                played.Points.Value is not int points || points < 0 ||
                (expectedPlayingPlayerIds != null && !remaining.Remove(row.PlayerId)))
                return incomplete;

            hasPlayer = true;
            sum += points;
        }

        if (!hasPlayer || remaining.Count > 0) return incomplete;
        if (sum != teamPoints) return new(teamPoints, sum, HistoricalPointsStatus.ConflictingTotals);
        return new(teamPoints, sum, expectedPlayingPlayerIds == null
            ? HistoricalPointsStatus.SourceSumMatches : HistoricalPointsStatus.Verified);
    }
}
