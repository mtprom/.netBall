using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public sealed record ScoringExample(ScoringDecision Decision, ScoringScore Difference)
{
    public static (IReadOnlyList<ScoringExample> Training, IReadOnlyList<ScoringExample> Evaluation)
        Prepare(IEnumerable<ScoringDecision> decisions, IEnumerable<TrainerStoryRevision> stories,
            DateOnly evaluationStart)
    {
        var split = TrainerStoryRevision.Split(stories, evaluationStart);
        var earlier = split.Training.Select(s => s.Revision).ToHashSet();
        var heldOut = split.Evaluation.Select(s => s.Revision).ToHashSet();
        var training = new List<ScoringExample>();
        var evaluation = new List<ScoringExample>();

        foreach (var decision in decisions)
        {
            if (decision.Choice is not (TrialChoice.Left or TrialChoice.Right)) continue;

            // Decisions already follow display order, including anonymous swaps.
            var (winner, loser) = decision.Choice == TrialChoice.Left
                ? (decision.Left, decision.Right) : (decision.Right, decision.Left);
            var a = winner.Features;
            var b = loser.Features;
            var example = new ScoringExample(decision, new(
                a.Rarity - b.Rarity, a.Departure - b.Departure, a.Magnitude - b.Magnitude,
                a.Significance - b.Significance, a.HistoricalContext - b.HistoricalContext,
                a.Narrative - b.Narrative));

            if (earlier.Contains(winner.Revision) && earlier.Contains(loser.Revision))
                training.Add(example);
            else if (heldOut.Contains(winner.Revision) && heldOut.Contains(loser.Revision))
                evaluation.Add(example);
            else
                throw new ArgumentException("Both revisions must belong to the same partition.", nameof(decisions));
        }

        return (training, evaluation);
    }
}
