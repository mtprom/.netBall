using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Api.Tests;

// The thresholds that decide whether a night is a story. The last score is the featured game.
public class ScoringWindowTests
{
    private static readonly DateOnly Start = new(2023, 12, 1);

    private static ScoringWindow? Window(params int[] scores) =>
        ScoringWindow.Measure(scores.Select((p, i) => new ScoringRow($"g{i:00}", Start.AddDays(i), 1, 7, p, $"g{i:00}")), $"g{scores.Length - 1:00}");

    [Theory]
    [InlineData(20, true)]
    [InlineData(19, false)]
    public void AHighNeedsTwentyPoints(int points, bool high) =>
        Assert.Equal(high, Window(17, 0, 4, 5, 4, points)!.Breakout() != null);

    [Fact]
    public void AHighMustBeatThePriorHighAndFollowFiveGames()
    {
        Assert.Null(Window(39, 0, 4, 5, 4, 39)!.Breakout());
        Assert.Null(Window(17, 0, 4, 5, 39));
    }

    [Theory]
    [InlineData(50, true)]
    [InlineData(49, false)]
    public void VolumeStartsAtFifty(int points, bool volume) =>
        Assert.Equal(volume, Window(60, 60, 60, 60, 60, points)!.QualifiesForVolume);

    [Theory]
    [InlineData(15, true)]
    [InlineData(16, false)]
    public void ASlumpIsHalfTheAverage(int points, bool slump) =>
        Assert.Equal(slump, Window(30, 30, 30, 30, 30, points)!.QualifiesForDrop);

    [Fact]
    public void OneHugeGameDoesNotMakeTheNextNightASlump() =>
        Assert.False(Window(10, 10, 10, 10, 70, 5)!.QualifiesForDrop);

    [Theory]
    [InlineData(20, true)]
    [InlineData(19, false)]
    public void EveryGameOfARunClearsTheFloor(int middle, bool run) =>
        Assert.Equal(run, Window(10, 10, 10, 10, 10, 30, middle, 30)!.Run() != null);

    [Fact]
    public void TwoGamesOnOneDateCannotBeOrdered()
    {
        var rows = Enumerable.Range(0, 6).Select(i => new ScoringRow($"g{i}", Start.AddDays(Math.Min(i, 4)), 1, 7, 10, ""));
        Assert.Null(ScoringWindow.Measure(rows, "g5"));
    }
}
