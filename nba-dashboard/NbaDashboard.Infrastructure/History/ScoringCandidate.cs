using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

// Offline coefficients per 100 feature points. Score differences are log odds.
public sealed record ScoringCandidate(double Rarity, double Departure, double Magnitude,
    double Significance, double HistoricalContext, double Narrative)
{
    public double Score(ScoringScore score) =>
        (Rarity * (double)score.Rarity + Departure * (double)score.Departure +
         Magnitude * (double)score.Magnitude + Significance * (double)score.Significance +
         HistoricalContext * (double)score.HistoricalContext + Narrative * (double)score.Narrative) / 100;

    public static ScoringCandidate? Fit(
        (IReadOnlyList<ScoringExample> Training, IReadOnlyList<ScoringExample> Evaluation) examples)
    {
        if (examples.Training.Count == 0) return null;

        // Minimize mean log(1 + exp(-w.x)) + lambda/2 * ||w||² by full-batch descent.
        // Six differences scaled to [-1,1] bound curvature by 6/4 + lambda.
        const double lambda = 0.1;
        const double step = 1 / (1.5 + lambda);
        var rows = examples.Training.Select(e => Features(e.Difference)).ToArray();
        var weights = new double[6];
        var gradient = new double[6];
        for (var iteration = 0; iteration < 400; iteration++)
        {
            Array.Clear(gradient);
            foreach (var row in rows)
            {
                var margin = 0d;
                for (var i = 0; i < weights.Length; i++)
                    margin += weights[i] * row[i];
                var error = 1 / (1 + Math.Exp(margin));
                for (var i = 0; i < weights.Length; i++)
                    gradient[i] -= error * row[i];
            }

            for (var i = 0; i < weights.Length; i++)
                weights[i] -= step * (gradient[i] / rows.Length + lambda * weights[i]);
        }

        return new(weights[0], weights[1], weights[2], weights[3], weights[4], weights[5]);
    }

    private static double[] Features(ScoringScore s) =>
        [(double)s.Rarity / 100, (double)s.Departure / 100, (double)s.Magnitude / 100,
         (double)s.Significance / 100, (double)s.HistoricalContext / 100, (double)s.Narrative / 100];
}
