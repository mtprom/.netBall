namespace NbaDashboard.Core.Editorial;

public static class ScoringHigh
{
    // How far a new high jumped past the old one, or null when it fell short of nearly double.
    // Compares against 9/5 and 2 exactly, even when the threshold is fractional.
    public static string? Leap(int points, int previous) =>
        previous <= 0 || 5L * points < 9L * previous ? null
        : points < 2L * previous ? "nearly doubled"
        : points == 2L * previous ? "doubled" : "more than doubled";
}
