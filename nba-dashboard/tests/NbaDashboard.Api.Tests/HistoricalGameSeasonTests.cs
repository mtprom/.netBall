using System.Globalization;
using NbaDashboard.Core.Editorial;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class HistoricalGameSeasonTests
{
    private static readonly IReadOnlyDictionary<int, HistoricalSeasonWindow> Windows =
        new Dictionary<int, HistoricalSeasonWindow>
        {
            [1946] = new(new(1946, 11, 1), new(1947, 4, 30)),
            [1999] = new(new(1999, 11, 1), new(2000, 6, 30)),
            [2019] = new(new(2019, 10, 1), new(2020, 10, 15)),
            [2020] = new(new(2020, 12, 1), new(2021, 7, 31)),
            [2023] = new(new(2023, 10, 1), new(2024, 6, 30))
        };

    [Theory]
    [InlineData("0024600001", "1946-11-01", 1946)]
    [InlineData("0044600001", "1947-04-30", 1946)]
    [InlineData("29900001", "2000-02-29", 1999)]
    [InlineData("0022300001", "2023-12-31", 2023)]
    [InlineData("22300001", "2024-01-01", 2023)]
    [InlineData("41900001", "2020-10-15", 2019)]
    [InlineData("0022000001", "2020-12-01", 2020)]
    public void AssignsProviderSeasonAcrossCalendarYears(string id, string date, int expectedYear)
    {
        var status = HistoricalGameSeason.Assign(
            HistoricalGameLeague.BaaNba, id, ParseDate(date), Windows, out var year);

        Assert.Equal(HistoricalGameSeasonStatus.Assigned, status);
        Assert.Equal(expectedYear, year);
    }

    [Theory]
    [InlineData(HistoricalGameLeague.BaaNba, "0041900001", "2020-10-16", HistoricalGameSeasonStatus.DateOutsideSeasonWindow)]
    [InlineData(HistoricalGameLeague.BaaNba, "0022000001", "2020-10-15", HistoricalGameSeasonStatus.DateOutsideSeasonWindow)]
    [InlineData(HistoricalGameLeague.BaaNba, "0021900001", "2019-09-30", HistoricalGameSeasonStatus.DateOutsideSeasonWindow)]
    [InlineData(HistoricalGameLeague.BaaNba, "0021900001", "2020-12-01", HistoricalGameSeasonStatus.DateOutsideSeasonWindow)]
    [InlineData(HistoricalGameLeague.BaaNba, "0022400001", "2024-01-01", HistoricalGameSeasonStatus.MissingSeasonWindow)]
    [InlineData(HistoricalGameLeague.BaaNba, "0021900001", null, HistoricalGameSeasonStatus.MissingProviderDate)]
    [InlineData(HistoricalGameLeague.BaaNba, "00219x0001", "2020-02-01", HistoricalGameSeasonStatus.UnsupportedGameId)]
    [InlineData(HistoricalGameLeague.Aba, "0021900001", "2020-02-01", HistoricalGameSeasonStatus.UnsupportedGameId)]
    public void RejectsRowsWithoutMatchingProviderSeasonEvidence(
        HistoricalGameLeague league, string id, string? date, HistoricalGameSeasonStatus expectedStatus)
    {
        var status = HistoricalGameSeason.Assign(league, id, date is null ? null : ParseDate(date), Windows, out var year);

        Assert.Equal(expectedStatus, status);
        Assert.Null(year);
    }

    [Fact]
    public void RejectsReversedSeasonWindow()
    {
        var windows = new Dictionary<int, HistoricalSeasonWindow>
        {
            [2019] = new(new(2020, 10, 15), new(2019, 10, 1))
        };

        var status = HistoricalGameSeason.Assign(
            HistoricalGameLeague.BaaNba, "0041900001", new(2020, 10, 15), windows, out var year);

        Assert.Equal(HistoricalGameSeasonStatus.InvalidSeasonWindow, status);
        Assert.Null(year);
    }

    private static DateOnly ParseDate(string date) => DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
