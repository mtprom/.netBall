using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public sealed class TrainerBatch
{
    private readonly ScoringReplay[] editions;
    private readonly TrainerStoryRevision[] stories;
    private readonly DateOnly cutoff;
    private readonly string prefix;

    public TrainerBatch(ScoringReplay[] editions, DateOnly evaluationStart)
    {
        this.editions = editions;
        cutoff = evaluationStart;
        prefix = $"held out from {cutoff:yyyy-MM-dd} / ";
        stories = editions.SelectMany(e => e.Selection.Decisions
            .Where(d => d.LeadReason != LeadDecision.BelowLeadThreshold)
            .Select(d => e.TrainerStory(d.Candidate.Story.StoryId))).ToArray();
    }

    public void Prepare(TrainerStore store, Func<int, string> name)
    {
        var split = TrainerStoryRevision.Split(stories, cutoff);
        if (split.Training.DistinctBy(s => s.Performance).Count() < 2 ||
            split.Evaluation.DistinctBy(s => s.Performance).Count() < 2)
            throw new InvalidDataException("Need two distinct eligible performances in each partition.");
        var training = new ScoringSampler(split.Training);
        var evaluation = new ScoringSampler(split.Evaluation);
        var session = new ScoringTrialSession(name);
        var trials = new List<(ScoringTrial, string, string)>();
        // Interleave held-out pairs so a partial session can still be evaluated.
        for (var round = 0; round < 20; round++)
        {
            Draw(training, 4);
            Draw(evaluation, 1);
        }
        store.Prepare(trials);

        void Draw(ScoringSampler sampler, int count)
        {
            for (var i = 0; i < count; i++)
            {
                if (sampler.Next() is not { } draw)
                    break;
                trials.Add((session.Next(draw.Pair), prefix + draw.SamplingReason, editions[0].Selection.Version));
            }
        }
    }

    public ScoringReview Review(TrainerStore store)
        => Review(store.Decisions());

    internal ScoringReview Review(IReadOnlyList<ScoringDecision> decisions)
    {
        var originals = stories.ToDictionary(s => s.Revision);
        foreach (var decision in decisions)
        foreach (var side in new[] { decision.Left, decision.Right })
        {
            if (!decision.SamplingReason.StartsWith(prefix, StringComparison.Ordinal) ||
                !originals.TryGetValue(side.Revision, out var story) ||
                side != ScoringDecision.Snapshot(story) || decision.ActiveModelVersion != editions[0].Selection.Version)
                throw new InvalidDataException("Saved comparison differs from the replay or cutoff.");
        }
        return ScoringReview.Prepare(ScoringExample.Prepare(decisions, stories, cutoff), editions);
    }
}
