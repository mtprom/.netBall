namespace NbaDashboard.Core;

/// <summary>
/// The NBA's own calendar. A day ends at midnight Eastern, so between 8 PM and midnight the UTC date is
/// already tomorrow. On September 30 that also puts UTC in the next season.
/// </summary>
public static class NbaCalendar
{
    public static readonly TimeZoneInfo Eastern = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    public static DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, Eastern));
    public static DateOnly Today() => DayOf(DateTime.UtcNow);

    /// <summary>The year a season starts in. Tipoff is in October, so spring belongs to the previous year.</summary>
    public static int SeasonOf(DateOnly day) => day.Month >= 10 ? day.Year : day.Year - 1;
    public static int CurrentSeason() => SeasonOf(Today());

    /// <summary>"2026-27" for the season that starts in 2026.</summary>
    public static string SeasonLabel(int year) => $"{year}-{(year + 1) % 100:D2}";
}
