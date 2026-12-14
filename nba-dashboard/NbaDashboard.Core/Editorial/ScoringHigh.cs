namespace NbaDashboard.Core.Editorial;

public static class ScoringHigh
{
    // The caller must verify the same player's scoring high in the same competition
    // strictly before this game. A maximum from a partial game log is insufficient.
    public static string? Describe(string player, int points, int? previousHigh, bool verified)
    {
        if (!verified || previousHigh is not > 0 || points <= previousHigh ||
            string.IsNullOrWhiteSpace(player))
            return null;

        var prior = previousHigh.Value;
        // Compare against 9/5 and 2 exactly, even when the threshold is fractional.
        if (5L * points < 9L * prior)
            return $"{player} scored {points} points, beating his previous high of {prior} by {points - prior}.";

        var phrase = points < 2L * prior ? "nearly doubled"
            : points == 2L * prior ? "doubled"
            : "more than doubled";
        return $"{player} {phrase} his previous high, jumping from {prior} to {points} points.";
    }
}
