using NbaDashboard.Core.Editorial;
using static NbaDashboard.Core.Editorial.HistoricalAppearance;

namespace NbaDashboard.Api.Tests;

public class HistoricalAppearanceTests
{
    [Fact]
    public void ZeroMinutesAndUnrecordedRatingPreserveRecordedPoints()
    {
        var line = new Played(HistoricalField<int>.Recorded(7),
            HistoricalField<decimal>.Recorded(0), HistoricalField<decimal>.Unrecorded);

        Assert.Equal(7, line.Points.Value);
        Assert.Equal(0m, line.Minutes.Value);
        Assert.Null(line.NetRating.Value);
        Assert.Equal(new HistoricalCoverage(1, 0, 0), HistoricalCoverage.Count([line], p => p.Points));
        Assert.Equal(new HistoricalCoverage(0, 0, 1), HistoricalCoverage.Count([line], p => p.NetRating));
    }

    [Fact]
    public void UnknownPointsLeaveOnlyAPointsGapAndDnpAddsNoAppearance()
    {
        var scoreless = new Played(HistoricalField<int>.Recorded(0),
            HistoricalField<decimal>.Recorded(12), HistoricalField<decimal>.Recorded(-3.5m));
        var missing = new Played(HistoricalField<int>.Unknown,
            HistoricalField<decimal>.Recorded(8), HistoricalField<decimal>.Recorded(0));
        HistoricalAppearance[] rows = [scoreless, missing, new DidNotPlay()];

        Assert.Equal(0, scoreless.Points.Value);
        Assert.Null(missing.Points.Value);
        Assert.Equal(new HistoricalCoverage(1, 1, 0), HistoricalCoverage.Count(rows, p => p.Points));
        Assert.Equal(new HistoricalCoverage(2, 0, 0), HistoricalCoverage.Count(rows, p => p.Minutes));
        Assert.Equal(new HistoricalCoverage(2, 0, 0), HistoricalCoverage.Count(rows, p => p.NetRating));
    }

    [Fact]
    public void DefaultFieldCannotSupplyAZeroOrHideAnUnknownRating()
    {
        var line = new Played(HistoricalField<int>.Recorded(3), HistoricalField<decimal>.Unrecorded, default);

        Assert.Null(line.NetRating.Value);
        Assert.Equal(new HistoricalCoverage(0, 1, 0), HistoricalCoverage.Count([line], p => p.NetRating));
        Assert.Equal(new HistoricalCoverage(1, 0, 0), HistoricalCoverage.Count([line], p => p.Points));
    }
}
