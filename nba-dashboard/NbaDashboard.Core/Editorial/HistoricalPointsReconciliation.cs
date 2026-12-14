namespace NbaDashboard.Core.Editorial;

public sealed record HistoricalPlayerAppearance(int PlayerId, HistoricalAppearance Appearance);

public enum HistoricalPointsStatus { IncompleteEvidence, Verified, ConflictingTotals }

// Reconciles one team's rows for one game. The caller supplies the independent
// team score and the expected identities of players who appeared in that game.
public sealed record HistoricalPointsReconciliation(
    int TeamPoints, long? PlayerPoints, HistoricalPointsStatus Status)
{
    public static HistoricalPointsReconciliation Reconcile(int teamPoints,
        IEnumerable<int> expectedPlayingPlayerIds, IEnumerable<HistoricalPlayerAppearance> rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(teamPoints);
        var incomplete = new HistoricalPointsReconciliation(teamPoints, null, HistoricalPointsStatus.IncompleteEvidence);
        var remaining = new HashSet<int>();
        foreach (var id in expectedPlayingPlayerIds)
        {
            if (id <= 0 || !remaining.Add(id)) return incomplete;
        }
        if (remaining.Count == 0) return incomplete;

        var seen = new HashSet<int>();
        long sum = 0;
        foreach (var row in rows)
        {
            if (row.PlayerId <= 0 || !seen.Add(row.PlayerId)) return incomplete;
            if (row.Appearance is HistoricalAppearance.DidNotPlay) continue;
            if (row.Appearance is not HistoricalAppearance.Played played ||
                played.Points.Value is not int points || points < 0 || !remaining.Remove(row.PlayerId))
                return incomplete;

            sum += points;
        }

        if (remaining.Count > 0) return incomplete;
        return new(teamPoints, sum,
            sum == teamPoints ? HistoricalPointsStatus.Verified : HistoricalPointsStatus.ConflictingTotals);
    }
}
