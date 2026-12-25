using NbaDashboard.Core;

namespace NbaDashboard.Api.Tests;

public class NbaCalendarTests
{
    [Theory]
    [InlineData("2026-10-01T03:59:59Z", "2026-09-30", 2025)]
    [InlineData("2026-10-01T04:00:00Z", "2026-10-01", 2026)]
    [InlineData("2027-01-01T04:59:59Z", "2026-12-31", 2026)]
    [InlineData("2027-01-01T05:00:00Z", "2027-01-01", 2026)]
    public void DayAndSeasonFollowEasternTime(string utc, string day, int season)
    {
        var actual = NbaCalendar.DayOf(DateTimeOffset.Parse(utc).UtcDateTime);
        Assert.Equal(DateOnly.Parse(day), actual);
        Assert.Equal(season, NbaCalendar.SeasonOf(actual));
    }
}
