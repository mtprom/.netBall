namespace NbaDashboard.Infrastructure.History;

// Strict agreement: ties remain in the denominator but earn no directional win.
public sealed record ScoringAgreement(int Total, int CandidateWins, int CandidateTies,
    int BaselineWins, int BaselineTies)
{
    public double? CandidateRate => Total == 0 ? null : (double)CandidateWins / Total;
    public double? BaselineRate => Total == 0 ? null : (double)BaselineWins / Total;

    public static (ScoringAgreement Overall, ScoringAgreement Identified, ScoringAgreement Anonymous)
        Measure(ScoringCandidate candidate,
            (IReadOnlyList<ScoringExample> Training, IReadOnlyList<ScoringExample> Evaluation) examples)
    {
        var results = examples.Evaluation.Select(e => (
            e.Decision.Anonymous,
            Candidate: Math.Sign(candidate.Score(e.Difference)),
            Baseline: Math.Sign(e.Difference.Total))).ToArray();

        return (Count(results), Count(results.Where(r => !r.Anonymous)), Count(results.Where(r => r.Anonymous)));

        static ScoringAgreement Count(IEnumerable<(bool Anonymous, int Candidate, int Baseline)> group)
        {
            int total = 0, wins = 0, ties = 0, baselineWins = 0, baselineTies = 0;
            foreach (var result in group)
            {
                total++;
                if (result.Candidate > 0) wins++;
                if (result.Candidate == 0) ties++;
                if (result.Baseline > 0) baselineWins++;
                if (result.Baseline == 0) baselineTies++;
            }
            return new(total, wins, ties, baselineWins, baselineTies);
        }
    }
}
