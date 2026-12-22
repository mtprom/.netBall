namespace NbaDashboard.Infrastructure.History;

public sealed record ScoringReview(int TrainingCount, int EvaluationCount, ScoringCandidate? ProposedWeights,
    ScoringAgreement? Overall, ScoringAgreement? Identified, ScoringAgreement? Anonymous,
    int EditionsCompared, IReadOnlyList<LeadChange> ChangedLeads, string Limitations)
{
    public LeadStability? Stability { get; init; }
    public string Units => "Pairwise log odds per 100 feature points. Baseline scores use ranking points.";

    public static ScoringReview Prepare(
        (IReadOnlyList<ScoringExample> Training, IReadOnlyList<ScoringExample> Evaluation) examples,
        IEnumerable<ScoringReplay> editions)
    {
        const string scope = "Directional choices only. Ties count as misses. " +
            "Lead examples reuse baseline eligibility and may include training games. Production is unchanged.";
        var candidate = ScoringCandidate.Fit(examples);
        if (candidate is null)
            return new(0, examples.Evaluation.Count, null, null, null, null, 0, [],
                "No training wins. Candidate comparisons are unavailable. " + scope);

        var agreement = ScoringAgreement.Measure(candidate, examples);
        var changes = new List<LeadChange>();
        var eligible = new List<(ScoringReplay Edition, DateOnly Date, string FullLead)>();
        int compared = 0;
        foreach (var edition in editions)
        {
            var leads = edition.CompareLead(candidate);
            compared++;
            if (leads.Candidate is { } lead)
                eligible.Add((edition, lead.Evidence.Featured.Date, lead.Story.StoryId));
            if (leads.Changed)
                changes.Add(new(leads.Baseline!.Evidence.Featured.Date, leads.Baseline.Story.StoryId,
                    leads.Candidate!.Story.StoryId, Describe(leads.Baseline), Describe(leads.Candidate)));
        }

        var limits = examples.Evaluation.Count == 0 ? "No held-out choices. " : "";
        if (compared == 0) limits += "No editions supplied. ";
        var stability = MeasureStability(examples.Training, eligible);
        if (stability is null) limits += "Stability requires two training wins and an eligible edition. ";
        return new(examples.Training.Count, examples.Evaluation.Count, candidate,
            agreement.Overall, agreement.Identified, agreement.Anonymous, compared, changes, limits + scope)
        {
            Stability = stability
        };
    }

    private static LeadExample Describe(NbaDashboard.Core.Editorial.RankedScoringStory lead)
    {
        var window = lead.Evidence.Window;
        return new(window.Featured.PlayerId, window.Featured.Points!.Value, window.PregameAverage, window.Baseline.Count);
    }

    private static LeadStability? MeasureStability(IReadOnlyList<ScoringExample> training,
        IReadOnlyList<(ScoringReplay Edition, DateOnly Date, string FullLead)> eligible)
    {
        if (training.Count < 2 || eligible.Count == 0) return null;

        var shifts = new List<LeadShift>();
        for (int omitted = 0; omitted < training.Count; omitted++)
        {
            var remaining = training.Where((_, index) => index != omitted).ToArray();
            var refit = ScoringCandidate.Fit((remaining, []))!;
            foreach (var (edition, date, fullLead) in eligible)
            {
                // Eligibility is fixed by the replay, independent of model weights.
                var refitLead = edition.CompareLead(refit).Candidate!.Story.StoryId;
                if (refitLead != fullLead)
                    shifts.Add(new(omitted, date, fullLead, refitLead));
            }
        }
        return new(training.Count, eligible.Count, shifts);
    }
}

public sealed record LeadExample(int PlayerId, int Points, decimal PregameAverage, int PriorAppearances);
public sealed record LeadChange(DateOnly Date, string Baseline, string Candidate,
    LeadExample BaselinePerformance, LeadExample CandidatePerformance);

public sealed record LeadStability(int Refits, int EligibleEditions, IReadOnlyList<LeadShift> Changes);
public sealed record LeadShift(int OmittedTrainingIndex, DateOnly Date, string FullLead, string RefitLead);
