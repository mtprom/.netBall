namespace NbaDashboard.Core.Editorial;

public interface IScoringClaim
{
    ScoringRow Featured { get; }
    ScoringWindow Window { get; }
    ScoringContext Context { get; }
    ScoringRun? Run => null;
    string ClaimKey { get; }
}

public sealed record ScoringStory<TClaim>(string StoryId, IReadOnlyList<TClaim> Claims);

public static class ScoringStories
{
    // One verified BAA/NBA replay. Keep the complete claims, including their source evidence.
    public static IReadOnlyList<ScoringStory<TClaim>> Group<TClaim>(IEnumerable<TClaim> claims)
        where TClaim : IScoringClaim
    {
        var performances = claims.GroupBy(c => (c.Featured.GameId, c.Featured.PlayerId))
            .OrderBy(g => g.Key.GameId, StringComparer.Ordinal).ThenBy(g => g.Key.PlayerId);
        var stories = new List<ScoringStory<TClaim>>();
        foreach (var performance in performances)
        {
            var ordered = performance.OrderBy(c => c.ClaimKey, StringComparer.Ordinal).ToArray();
            var row = ordered[0].Featured;
            if (ordered.Any(c => c.Featured != row))
                throw new ArgumentException("Conflicting featured rows for one performance.", nameof(claims));
            if (ordered.DistinctBy(c => c.ClaimKey).Count() != ordered.Length)
                throw new ArgumentException("Duplicate claim key for one performance.", nameof(claims));

            var id = FormattableString.Invariant($"scoring:{row.GameId}:{row.PlayerId}");
            stories.Add(new(id, Array.AsReadOnly(ordered)));
        }
        return stories.AsReadOnly();
    }
}
