namespace NbaDashboard.Core.Editorial;

// Participation comes from the source, never from minutes or a missing stat.
public abstract record HistoricalAppearance
{
    private HistoricalAppearance() { }

    public sealed record DidNotPlay : HistoricalAppearance;
    public sealed record Played(
        HistoricalField<int> Points,
        HistoricalField<decimal> Minutes,
        HistoricalField<decimal> NetRating) : HistoricalAppearance;
}

public enum HistoricalFieldState { Unknown, Recorded, Unrecorded }

public readonly record struct HistoricalField<T> where T : struct
{
    public HistoricalFieldState State { get; }
    public T? Value { get; }

    private HistoricalField(HistoricalFieldState state, T? value) => (State, Value) = (state, value);

    public static HistoricalField<T> Unknown => default;
    public static HistoricalField<T> Recorded(T value) => new(HistoricalFieldState.Recorded, value);
    public static HistoricalField<T> Unrecorded => new(HistoricalFieldState.Unrecorded, null);
}

// Counts for one field on supplied, reconciled rows. These cannot establish
// whether all expected games or appearances were supplied.
public sealed record HistoricalCoverage(int Recorded, int Unknown, int Unrecorded)
{
    public static HistoricalCoverage Count<T>(IEnumerable<HistoricalAppearance> rows,
        Func<HistoricalAppearance.Played, HistoricalField<T>> field) where T : struct
    {
        int recorded = 0, unknown = 0, unrecorded = 0;
        foreach (var row in rows)
        {
            if (row is HistoricalAppearance.DidNotPlay) continue;
            if (row is not HistoricalAppearance.Played line)
                throw new ArgumentException("Missing participation evidence.", nameof(rows));

            switch (field(line).State)
            {
                case HistoricalFieldState.Recorded: recorded++; break;
                case HistoricalFieldState.Unknown: unknown++; break;
                case HistoricalFieldState.Unrecorded: unrecorded++; break;
            }
        }
        return new(recorded, unknown, unrecorded);
    }
}
