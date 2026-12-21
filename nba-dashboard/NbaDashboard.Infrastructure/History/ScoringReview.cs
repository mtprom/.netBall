namespace NbaDashboard.Infrastructure.History;

public sealed record ScoringReview(int TrainingCount, int EvaluationCount, ScoringCandidate? ProposedWeights,
    ScoringAgreement? Overall, ScoringAgreement? Identified, ScoringAgreement? Anonymous,
    int EditionsCompared, IReadOnlyList<LeadChange> ChangedLeads, string Limitations)
{
    public string Units => "Pairwise log odds per 100 feature points. Baseline scores use ranking points.";

    public static ScoringReview Prepare(
        (IReadOnlyList<ScoringExample> Training, IReadOnlyList<ScoringExample> Evaluation) examples,
        IEnumerable<ScoringReplay> editions)
    {
        const string scope = "Synthetic directional choices only. Ties count as misses. " +
            "Lead examples reuse baseline eligibility and may include training games. Production is unchanged.";
        var candidate = ScoringCandidate.Fit(examples);
        if (candidate is null)
            return new(0, examples.Evaluation.Count, null, null, null, null, 0, [],
                "No training wins. Candidate comparisons are unavailable. " + scope);

        var agreement = ScoringAgreement.Measure(candidate, examples);
        var changes = new List<LeadChange>();
        int compared = 0;
        foreach (var edition in editions)
        {
            var leads = edition.CompareLead(candidate);
            compared++;
            if (leads.Changed)
                changes.Add(new(leads.Baseline!.Evidence.Featured.Date, leads.Baseline.Story.StoryId,
                    leads.Candidate!.Story.StoryId));
        }

        var limits = examples.Evaluation.Count == 0 ? "No held-out choices. " : "";
        if (compared == 0) limits += "No editions supplied. ";
        return new(examples.Training.Count, examples.Evaluation.Count, candidate,
            agreement.Overall, agreement.Identified, agreement.Anonymous, compared, changes, limits + scope);
    }
}

public sealed record LeadChange(DateOnly Date, string Baseline, string Candidate);
