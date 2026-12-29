using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Api.Tests;

// Which season stories print, and in what order.
public class SeasonPicksTests
{
    [Fact]
    public void ANightWithoutStoriesPrintsNone()
    {
        var picks = SeasonPicks.From([]);
        Assert.Null(picks.Lead);
        Assert.Empty(picks.Briefs);
    }

    [Fact]
    public void FiftyPrintsAndAnythingLessDoesNot()
    {
        var picks = SeasonPicks.From([Story(1, [54, 47, 47, 47, 46], 50), Story(2, [54, 47, 47, 47, 47], 50)]);
        Assert.Null(picks.Lead);
        Assert.Equal(50m, Assert.Single(picks.Briefs).Score);
        Assert.True(Story(2, [54, 47, 47, 47, 47], 50).Score < 50m);
    }

    [Fact]
    public void SeventyFiveLeadsAndAnythingLessDoesNot()
    {
        Assert.Equal(75m, SeasonPicks.From([Story(1, [24, 20, 20, 20, 20], 40)]).Lead!.Score);
        Assert.Null(SeasonPicks.From([Story(1, [25, 20, 20, 20, 20], 40)]).Lead);
    }

    [Fact]
    public void ACrowdedNightPrintsOneLeadAndTwoBriefsInAFixedOrder()
    {
        var tied = Enumerable.Range(1, 12).Select(id => Story(id, [17, 0, 4, 5, 4], 39)).Reverse();
        var picks = SeasonPicks.From(tied);
        Assert.Equal(1, picks.Lead!.Featured.PlayerId);
        Assert.Equal([2, 3], picks.Briefs.Select(s => s.Featured.PlayerId));
    }

    [Fact]
    public void WithoutALeadThereAreStillOnlyTwoBriefs()
    {
        var picks = SeasonPicks.From(Enumerable.Range(1, 3).Select(id => Story(id, [54, 47, 47, 47, 46], 50)));
        Assert.Null(picks.Lead);
        Assert.Equal(2, picks.Briefs.Count);
    }

    [Fact]
    public void OnePerformanceTellsOnlyItsStrongestAngle()
    {
        var high = Story(1, [10, 10, 10, 10, 10, 22, 23], 60);
        var streak = high with { Angle = SeasonAngle.Streak, Run = high.Window.Run() };
        Assert.NotNull(streak.Run);
        var picks = SeasonPicks.From([streak, high]);
        Assert.Equal(high.Score > streak.Score ? SeasonAngle.High : SeasonAngle.Streak, picks.Lead!.Angle);
        Assert.Empty(picks.Briefs);
    }

    [Fact]
    public void ATeamKeepsAStoryTheCrowdedPaperHadNoRoomFor()
    {
        // The helper gives each player a team with the same number.
        var picks = SeasonPicks.From(Enumerable.Range(1, 12).Select(id => Story(id, [17, 0, 4, 5, 4], 39)));
        Assert.DoesNotContain(picks.Briefs, s => s.Featured.TeamId == 9);
        Assert.Equal(9, picks.For(9).Lead!.Featured.PlayerId);
        Assert.Empty(picks.For(9).Briefs);
        Assert.Null(picks.For(99).Lead);
    }

    // A one-player night: team score 100, opponent 120, and the opponent's first game.
    private static SeasonStory Story(int id, int[] prior, int points)
    {
        var date = new DateOnly(2023, 12, 10);
        var game = $"game{id:D2}";
        var season = prior.Select((p, i) => new PlayerLine($"prior{id}-{i}", date.AddDays(i - prior.Length), id, id, p))
            .Append(new(game, date, id, id, points));
        var window = ScoringWindow.Measure(season, game)!;
        return new(window.IsHigh ? SeasonAngle.High : SeasonAngle.Volume, window, new(100, id + 20, 120), null, null, []);
    }
}
