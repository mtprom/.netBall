namespace NbaDashboard.Infrastructure.History;

public sealed record OfflineScoringVersion(string Id, ScoringReview? Report);

// Single offline session. The baseline uses the existing replay ranking.
public sealed class OfflineScoringVersions
{
    private readonly Stack<OfflineScoringVersion> previous = new();
    private OfflineScoringVersion? pending;
    private int sequence;

    public OfflineScoringVersion Active { get; private set; } = new("baseline", null);

    public OfflineScoringVersion Review(ScoringReview report)
    {
        pending = new($"offline-{++sequence}", report);
        return pending;
    }

    public bool Approve(OfflineScoringVersion reviewed)
    {
        // Only the exact version returned for the latest review in this session qualifies.
        if (pending?.Report?.ProposedWeights is null || !ReferenceEquals(pending, reviewed))
            return false;

        previous.Push(Active);
        Active = pending;
        pending = null;
        return true;
    }

    public bool Rollback()
    {
        if (!previous.TryPop(out var prior)) return false;

        Active = prior;
        pending = null;
        return true;
    }
}
