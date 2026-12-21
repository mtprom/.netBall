using System.Numerics;

namespace NbaDashboard.Infrastructure.History;

// One offline session per partition from TrainerStoryRevision.Split.
// Supply preferred revisions first. Fingerprints do not encode chronology.
public sealed class ScoringSampler
{
    private readonly TrainerStoryRevision[] stories;
    private readonly Random random;
    private readonly ScoringCandidate? candidate;
    private readonly HashSet<(int Left, int Right)> drawn = [];

    public ScoringSampler(IEnumerable<TrainerStoryRevision> partition, Random? random = null,
        ScoringCandidate? candidate = null)
    {
        this.candidate = candidate;
        var unique = partition.DistinctBy(s => s.Performance);
        stories = candidate is null
            ? unique.OrderBy(s => s.Candidate.Score.Total).ToArray()
            : unique.OrderBy(s => candidate.Score(s.Candidate.Score)).ToArray();
        this.random = random ?? Random.Shared;
    }

    public (ScoringComparison Pair, string SamplingReason)? Next()
    {
        long count = stories.Length;
        var remaining = count * (count - 1) / 2 - drawn.Count;
        if (remaining == 0)
            return null;

        // Reserve one draw in five on average for uniform calibration.
        var control = random.Next(5) == 0;
        var indices = control ? RandomPair(random.NextInt64(remaining)) : ClosestPair();
        drawn.Add(indices);
        var pair = new ScoringComparison(stories[indices.Left], stories[indices.Right]);
        return (pair, control ? "random control" : "close scores");
    }

    private (int Left, int Right) ClosestPair() =>
        candidate is null
            ? ClosestPair(s => s.Candidate.Score.Total)
            : ClosestPair(s => candidate.Score(s.Candidate.Score));

    private (int Left, int Right) ClosestPair<T>(Func<TrainerStoryRevision, T> score)
        where T : INumber<T>, IMinMaxValue<T>
    {
        var best = (0, 0);
        var smallest = T.MaxValue;
        for (var i = 0; i < stories.Length; i++)
        {
            for (var j = i + 1; j < stories.Length; j++)
            {
                if (drawn.Contains((i, j)))
                    continue;

                var gap = score(stories[j]) - score(stories[i]);
                if (gap < smallest)
                {
                    smallest = gap;
                    best = (i, j);
                }
                break; // Later partners cannot be closer in score order.
            }
        }
        return best;
    }

    private (int Left, int Right) RandomPair(long index)
    {
        for (var i = 0; i < stories.Length; i++)
            for (var j = i + 1; j < stories.Length; j++)
                if (!drawn.Contains((i, j)) && index-- == 0)
                    return (i, j);

        throw new InvalidOperationException("No remaining pair at the sampled index.");
    }
}
