namespace NbaDashboard.Core.Editorial;

public readonly record struct HistoricalSeasonWindow(DateOnly FirstDate, DateOnly LastDate);

public enum HistoricalGameSeasonStatus
{
    UnsupportedGameId,
    MissingSeasonWindow,
    InvalidSeasonWindow,
    MissingProviderDate,
    DateOutsideSeasonWindow,
    Assigned
}

public static class HistoricalGameSeason
{
    public static HistoricalGameSeasonStatus Assign(
        HistoricalGameLeague league,
        string? rawGameId,
        DateOnly? providerDate,
        IReadOnlyDictionary<int, HistoricalSeasonWindow> windowsByStartYear,
        out int? seasonStartYear)
    {
        seasonStartYear = null;
        if (!HistoricalGameId.TryNormalize(league, rawGameId, out var canonicalId))
            return HistoricalGameSeasonStatus.UnsupportedGameId;

        // The audited NBA ID format encodes a two-digit start year after the prefix.
        // Its century split starts at the inaugural 1946–47 season.
        var yearCode = (canonicalId[3] - '0') * 10 + (canonicalId[4] - '0');
        var startYear = (yearCode >= 46 ? 1900 : 2000) + yearCode;
        if (!windowsByStartYear.TryGetValue(startYear, out var window))
            return HistoricalGameSeasonStatus.MissingSeasonWindow;

        if (window.FirstDate > window.LastDate)
            return HistoricalGameSeasonStatus.InvalidSeasonWindow;

        if (providerDate is not { } date)
            return HistoricalGameSeasonStatus.MissingProviderDate;

        if (date < window.FirstDate || date > window.LastDate)
            return HistoricalGameSeasonStatus.DateOutsideSeasonWindow;

        seasonStartYear = startYear;
        return HistoricalGameSeasonStatus.Assigned;
    }
}
