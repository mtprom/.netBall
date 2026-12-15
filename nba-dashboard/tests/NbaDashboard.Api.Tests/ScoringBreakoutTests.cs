using NbaDashboard.Core.Editorial;
using NbaDashboard.Infrastructure.History;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class ScoringBreakoutTests
{
    private const int Reserve = 7;
    private static readonly DateOnly Start = new(2023, 12, 1);
    private static readonly HistoricalStageScope Season =
        new(HistoricalGameLeague.BaaNba, HistoricalCompetition.RegularSeason, 2023);

    [Fact]
    public void ReserveBreakoutFollowsThePlayerAcrossTeamsAndKeepsProof()
    {
        var result = Discover([17, 0, null, 4, 5, 4, 39, 60], 7);
        Assert.NotNull(result);
        var fact = result.Fact;
        Assert.Equal(39, fact.Featured.Points);
        Assert.Equal(Reserve, fact.Featured.PlayerId);
        Assert.Equal(11, fact.Featured.TeamId);
        Assert.Equal(6m, fact.PregameAverage);
        Assert.Equal(5, fact.Baseline.Count);
        Assert.Equal(17, fact.PriorHigh);
        var high = Assert.Single(fact.PriorLeaders);
        Assert.Equal(10, high.TeamId);
        Assert.Equal("box:1", high.SourceRow);
        Assert.Equal("0022300001", high.GameId);
        Assert.Equal("0022300003", Assert.Single(fact.DidNotPlay).GameId);
        Assert.Equal(Start, result.Coverage.ContinuousVerifiedStart);
        Assert.Equal(Start.AddDays(6), result.Coverage.Scope.Interval.LastDate);
        Assert.Equal("schedule:v1", result.Coverage.ExpectedSourceVersion);
        Assert.Equal("boxes:v1", result.Coverage.StagedSourceVersion);
        Assert.Equal("scoring-breakout:v1", fact.RuleVersion);
    }

    [Fact]
    public void KeepsEveryTiedPriorLeaderInDateOrder()
    {
        var result = Discover([17, 0, 17, 0, 1, 39], 6);
        Assert.NotNull(result);
        Assert.Equal(new[] { "box:1", "box:3" }, result.Fact.PriorLeaders.Select(x => x.SourceRow));
    }

    [Fact]
    public void MissingFormerTeamGameOrInventoryOnlyBlocksComparison()
    {
        int?[] scores = [50, 17, 0, 4, 5, 4, 39];
        Assert.Null(Discover(scores, 7, omitFirst: true));
        Assert.Null(Discover([17, 0, 4, 5, 4, 39], 6, inventory: true));
    }

    [Fact]
    public void RequiresEstablishedSampleMeaningfulVolumeAndAnOutrightHigh()
    {
        Assert.Null(Discover([39], 1));
        Assert.Null(Discover([17, 0, null, 4, 5, 39], 6));
        Assert.Null(Discover([17, 0, 4, 5, 4, 19], 6));
        Assert.NotNull(Discover([17, 0, 4, 5, 4, 20], 6));
        Assert.Null(Discover([39, 0, 4, 5, 4, 39], 6));
        Assert.Null(Discover([17, 0, 4, 5, 4, null], 6));
        Assert.Null(Discover([17, 0, 4, 5, 4, 39, 30], 6, sameDay: true));
    }

    [Fact]
    public void GroupsVerifiedWindowsWithoutMergingOpponentsOrSeparateGames()
    {
        int?[] scores = [17, 0, null, 17, 5, 4, 6, 39, 45];
        var full = Discover(scores, 8)!;
        var recent = Discover(scores, 8, firstDay: 2)!;
        var opponent = Discover(scores, 8, player: 9)!;
        var later = Discover(scores, 9)!;
        VerifiedScoringBreakout[] input = [recent, later, opponent, full];

        var stories = ScoringStories.Group(input);
        var reordered = ScoringStories.Group(input.Reverse());
        Assert.Equal(stories.Select(s => s.StoryId), reordered.Select(s => s.StoryId));
        Assert.Equal(3, stories.Select(s => s.StoryId).Distinct().Count());
        foreach (var result in new[] { stories, reordered })
        {
            Assert.Collection(result,
                story => Assert.Collection(story.Claims,
                    claim => Assert.Same(full, claim), claim => Assert.Same(recent, claim)),
                story => Assert.Same(opponent, Assert.Single(story.Claims)),
                story => Assert.Same(later, Assert.Single(story.Claims)));
        }
        Assert.Equal(stories[0].StoryId, Assert.Single(ScoringStories.Group(new[] { recent })).StoryId);
        Assert.Equal(2, full.Fact.PriorLeaders.Count);
        Assert.Single(recent.Fact.PriorLeaders);
        Assert.Single(full.Fact.DidNotPlay);
        Assert.Equal(39, opponent.Fact.Featured.Points);
        Assert.NotEqual(full.Fact.Featured.TeamId, opponent.Fact.Featured.TeamId);
    }

    [Fact]
    public void RejectsAmbiguousClaimsInsteadOfChoosingByInputOrder()
    {
        var claim = Discover([17, 0, 4, 5, 4, 39], 6)!;
        Assert.Throws<ArgumentException>(() => ScoringStories.Group(new[] { claim, claim }));

        var corrected = Discover([17, 0, 4, 5, 4, 6, 40], 7, firstDay: 2)!;
        var original = Discover([17, 0, 4, 5, 4, 6, 39], 7)!;
        Assert.Throws<ArgumentException>(() => ScoringStories.Group(new[] { original, corrected }));
    }

    [Fact]
    public void RepeatedFiftiesQualifyBelowAndAtThePriorHigh()
    {
        int?[] scores = [55, 40, null, 40, 40, 40, 50, 55, 75];
        var first = Assert.IsType<VerifiedScoringVolume>(Assert.Single(Claims(scores, 7)));
        var second = Assert.IsType<VerifiedScoringVolume>(Assert.Single(Claims(scores, 8)));
        Assert.Equal(50, first.Featured.Points);
        Assert.Equal(43m, first.Fact.PregameAverage);
        Assert.Equal(55, first.Fact.PriorHigh);
        Assert.Equal("box:1", Assert.Single(first.Fact.PriorLeaders).SourceRow);
        Assert.Equal("box:3", Assert.Single(first.Fact.DidNotPlay).SourceRow);
        Assert.Equal(Start.AddDays(6), first.Coverage.Scope.Interval.LastDate);
        Assert.Equal("scoring-volume:v1:20231201", first.ClaimKey);
        Assert.Equal(first.Featured, second.Fact.Baseline.Last());
        Assert.Equal(2, ScoringStories.Group(new[] { first, second }).Count);
    }

    [Fact]
    public void OutrightHighAndVolumeShareOneStoryAndProof()
    {
        var claims = Claims([17, 0, 4, 5, 4, 58], 6);
        var story = Assert.Single(ScoringStories.Group(claims.Reverse()));
        Assert.Equal("scoring:0022300006:7", story.StoryId);
        Assert.Equal(2, story.Claims.Count);
        var breakout = Assert.IsType<VerifiedScoringBreakout>(story.Claims[0]);
        var volume = Assert.IsType<VerifiedScoringVolume>(story.Claims[1]);
        Assert.Same(breakout.Coverage, volume.Coverage);
        Assert.Same(breakout.Fact.Baseline, volume.Fact.Baseline);
        Assert.Equal(6m, volume.Fact.PregameAverage);
    }

    [Fact]
    public void VolumeRequiresFiftyAndVerifiedPregameEvidence()
    {
        Assert.Empty(Claims([55, 40, 40, 40, 40, 49], 6));
        Assert.Empty(Claims([55, 40, null, 40, 40, 50], 6));
        Assert.Empty(Claims([55, 40, 40, 40, 40, null], 6));
        Assert.Empty(Claims([55, 40, 40, 40, 40, 50], 6, inventory: true));
        Assert.Empty(Claims([55, 40, 40, 40, 40, 50, 60], 6, sameDay: true));
    }

    [Fact]
    public void RecordedZeroCanLeadAheadOfAFiftyWithPregameProof()
    {
        var (stage, expected) = Stage([30, 28, null, 30, 32, 30, 0, 80], 7, false, false, false, 1,
            [55, 40, 40, 40, 40, 40, 50, 80]);
        var claims = new[] { 9, Reserve }.SelectMany(player =>
            HistoricalBreakouts.FindClaims(stage, "boxes:v1", expected, Start, "0022300007", player));
        var selection = ScoringSelection.Select(claims);
        var lead = selection.Lead;
        Assert.NotNull(lead);
        Assert.Equal("scoring-drop:v1:20231201", lead.Evidence.ClaimKey);
        var drop = Assert.IsType<VerifiedScoringDrop>(lead.Evidence);
        Assert.Equal(Start, drop.Coverage.ContinuousVerifiedStart);
        Assert.Equal(Start.AddDays(6), drop.Coverage.Scope.Interval.LastDate);
        Assert.Equal("scoring-drop-ranking:v1", lead.Version);
        Assert.Equal(new ScoringScore(100, 100, 100, 45, 100, 100), lead.Score);
        Assert.Equal(0, lead.Evidence.Featured.Points);
        Assert.Equal("box:7", lead.Evidence.Featured.SourceRow);
        Assert.Equal(30m, lead.Evidence.Window.PregameAverage);
        Assert.Equal(5, lead.Evidence.Window.Baseline.Count);
        Assert.Equal("box:3", Assert.Single(lead.Evidence.Window.DidNotPlay).SourceRow);
        Assert.Equal(50, Assert.Single(selection.Briefs).Evidence.Featured.Points);
    }

    [Fact]
    public void DropRequiresVerifiedPlayAndFivePriorAppearances()
    {
        Assert.Empty(Claims([30, 30, 30, 30, 30, null], 6));
        Assert.Empty(Claims([30, 30, 30, 30, null, 0], 6));
        Assert.Empty(Claims([30, 30, 30, 30, 30, 0], 6, inventory: true));
        var (stage, expected) = Stage([30, 30, 30, 30, 30, 30, 0], 7, true, false, false, 1);
        Assert.Empty(HistoricalBreakouts.FindClaims(stage, "boxes:v1", expected, Start, "0022300007", Reserve));
    }

    [Fact]
    public void DropRequiresBothAbsoluteAndRelativeDeclinesBelowTypicalProduction()
    {
        Assert.Empty(Claims([30, 30, 30, 30, 30, 27], 6));
        Assert.Empty(Claims([20, 20, 20, 20, 20, 6], 6));
        Assert.Empty(Claims([40, 40, 40, 40, 40, 21], 6));
        Assert.Empty(Claims([80, 5, 5, 5, 5, 5], 6));
        var claim = Assert.Single(Claims([30, 30, 30, 30, 30, 15], 6));
        Assert.Equal("scoring-drop:v1:20231201", claim.ClaimKey);
    }

    [Fact]
    public void DropRequiresAtLeastTenPointsBelowTheMedianEvenWithAnOutlier()
    {
        Assert.Empty(Claims([80, 1, 1, 1, 1, 0], 6));
        Assert.Empty(Claims([45, 9, 9, 9, 9, 0], 6));
        var drop = Assert.IsType<VerifiedScoringDrop>(Assert.Single(Claims([45, 10, 10, 10, 10, 0], 6)));
        Assert.Equal(10m, drop.Window.PregameMedian);
    }

    [Fact]
    public void ReserveOnLosingSideOutranksRoutineFiftyInSameGame()
    {
        var (stage, expected) = Stage([17, 0, 4, 5, 4, 39, 60], 6, false, false, false, 1,
            [55, 40, 40, 40, 40, 50, 60]);
        var claims = new[] { 9, Reserve }.SelectMany(player =>
            HistoricalBreakouts.FindClaims(stage, "boxes:v1", expected, Start, "0022300006", player));

        var ranked = ScoringRanking.Rank(claims);
        Assert.Equal(2, ranked.Count);
        var lead = ranked[0];
        Assert.Equal("scoring-ranking:v1", lead.Version);
        Assert.Equal(Reserve, lead.Evidence.Featured.PlayerId);
        Assert.Equal(6m, lead.Evidence.Window.PregameAverage);
        Assert.Equal(17, lead.Evidence.Window.PriorHigh);
        Assert.Equal(39, lead.Evidence.Featured.Points);
        Assert.Equal(50, ranked[1].Evidence.Featured.Points);
        Assert.Equal(43m, ranked[1].Evidence.Window.PregameAverage);
        Assert.Equal(new ScoringScore(100, 100, 65, 45, 100, 100), lead.Score);
        Assert.Equal(86.5m, lead.Score.Total);
        Assert.Equal(45m, ranked[1].Score.Significance);
        Assert.True(lead.Score.Total > ranked[1].Score.Total);
        Assert.Equal("game:6", lead.Evidence.Context.Result.SourceRow);
        Assert.Equal(5, lead.Evidence.Context.OpponentHistory.Count);
        Assert.Equal(4, ranked[1].Evidence.Context.OpponentHistory.Count);
        Assert.All(lead.Evidence.Context.OpponentHistory, g => Assert.True(g.Date < lead.Evidence.Featured.Date));

        var selection = ScoringSelection.Select(claims);
        Assert.Equal(Reserve, selection.Lead!.Evidence.Featured.PlayerId);
        Assert.Equal(9, Assert.Single(selection.Briefs).Evidence.Featured.PlayerId);
        Assert.Equal(2, selection.Library.Count);
    }

    [Fact]
    public void UsesTeamShareAndNeutralStrengthForAnUnseenOpponent()
    {
        var (stage, expected) = Stage([17, 0, 4, 5, 4, 39], 6, false, false, false, 1,
            featuredTeammate: 61, featuredOpponent: 30);
        var claims = HistoricalBreakouts.FindClaims(stage, "boxes:v1", expected, Start, "0022300006", Reserve);
        var story = Assert.Single(ScoringRanking.Rank(claims));
        Assert.Empty(story.Evidence.Context.OpponentHistory);
        Assert.Equal(78m, story.Score.Narrative);
        Assert.Equal(50m, story.Score.Significance);
    }

    [Fact]
    public void ScoresTheWidestWindowOnceKeepingAllClaims()
    {
        int?[] scores = [17, 0, 4, 5, 4, 6, 58];
        var claims = Claims(scores, 7);
        var shorter = Discover(scores, 7, firstDay: 2)!;
        var combined = Assert.Single(ScoringRanking.Rank(claims.Reverse().Prepend(shorter)));
        Assert.Equal(3, combined.Story.Claims.Count);
        Assert.Same(claims[0], combined.Evidence);
        Assert.Equal(Assert.Single(ScoringRanking.Rank(claims.Take(1))).Score, combined.Score);
    }

    [Fact]
    public void ExactTiesPreferMoreAppearancesThenOrdinalId()
    {
        var first = Claims([50, 50, 50, 50, 50, 50], 6);
        var second = Claims([50, 50, 50, 50, 50, 50, 50], 7);
        var third = Claims([50, 50, 50, 50, 50, 50, null, 50], 8);
        var input = third.Concat(first).Concat(second);
        foreach (var claims in new[] { input, input.Reverse() })
        {
            var ranked = ScoringRanking.Rank(claims);
            Assert.Single(ranked.Select(r => r.Score.Total).Distinct());
            Assert.Equal(new[] { "0022300007", "0022300008", "0022300006" },
                ranked.Select(r => r.Evidence.Featured.GameId));
        }
    }

    [Fact]
    public void RepeatedLowRetainsPriorZerosAndLosesRarityCredit()
    {
        var claims = Claims([0, 16, 22, 28, 30, 30, 0], 7);
        var selection = ScoringSelection.Select(claims);
        var lead = selection.Lead;
        Assert.NotNull(lead);
        Assert.Equal(21m, lead.Evidence.Window.PregameAverage);
        Assert.Equal(25m, lead.Evidence.Window.PregameMedian);
        Assert.Equal(new ScoringScore(500m / 6, 70, 2500m / 30, 65, 50, 100), lead.Score);

        var frequent = ScoringSelection.Select(Claims([0, 0, 22, 28, 30, 30, 0], 7));
        Assert.Null(frequent.Lead);
        Assert.Equal(400m / 6, Assert.Single(frequent.Briefs).Score.Rarity);
    }

    [Fact]
    public void SustainedRunCanLeadWithoutANewHigh()
    {
        var (stage, expected) = Stage([10, 10, 10, 10, 10, 40, null, 40, 40, 80], 9, false, false, false, 1,
            [55, 40, 40, 40, 40, 40, 40, 40, 50, 80]);
        var claims = new[] { 9, Reserve }.SelectMany(player =>
            HistoricalBreakouts.FindClaims(stage, "boxes:v1", expected, Start, "0022300009", player));
        var selection = ScoringSelection.Select(claims);
        var lead = selection.Lead;
        Assert.NotNull(lead);
        Assert.Equal("scoring-run:v1:20231201", Assert.Single(lead.Story.Claims).ClaimKey);
        Assert.Equal("scoring-run-ranking:v1", lead.Version);
        Assert.Equal(new ScoringScore(100, 100, 4000m / 60, 45, 100, 100), lead.Score);
        Assert.Equal(50, Assert.Single(selection.Briefs).Evidence.Featured.Points);
    }

    [Fact]
    public void RunKeepsIndependentRowsAndSharesOneStoryWithVolumeAndBreakout()
    {
        var claims = Claims([0, 10, 10, 10, 20, 20, null, 25, 50, 60], 9);
        var run = Assert.Single(claims.OfType<VerifiedScoringRun>());
        Assert.Equal(10m, run.Run.EarlierAverage);
        Assert.Equal(95m / 3, run.Run.RecentAverage);
        Assert.Equal(new[] { "box:1", "box:2", "box:3", "box:4", "box:5" },
            run.Run.Earlier.Select(r => r.SourceRow));
        Assert.Equal(new[] { "box:6", "box:8", "box:9" }, run.Run.Recent.Select(r => r.SourceRow));
        Assert.Equal("box:7", Assert.Single(run.Window.DidNotPlay).SourceRow);
        Assert.Same(run.Coverage, Assert.Single(claims.OfType<VerifiedScoringVolume>()).Coverage);
        Assert.Equal(Start, run.Coverage.ContinuousVerifiedStart);
        Assert.Equal(Start.AddDays(8), run.Coverage.Scope.Interval.LastDate);
        var ranked = Assert.Single(ScoringRanking.Rank(claims.Reverse()));
        Assert.Equal(3, ranked.Story.Claims.Count);
        Assert.IsType<VerifiedScoringBreakout>(ranked.Evidence);
        Assert.Equal(claims.Max(c => Assert.Single(ScoringRanking.Rank(new[] { c })).Score.Total),
            ranked.Score.Total);
    }

    [Fact]
    public void GroupedRunCanOutscoreItsSingleGame()
    {
        var claims = Claims([10, 10, 10, 10, 10, 40, 40, 41], 8);
        Assert.Equal(2, claims.Count);
        var ranked = Assert.Single(ScoringRanking.Rank(claims));
        Assert.IsType<VerifiedScoringRun>(ranked.Evidence);
        Assert.Equal(ranked.Evidence, Assert.Single(ScoringRanking.Rank(claims.Reverse())).Evidence);
    }

    [Fact]
    public void RunRequiresThreeQualifyingAppearancesAndFiveEarlierOnes()
    {
        Assert.Empty(Claims([10, 10, 10, 10, null, 40, 40, 40], 8));
        Assert.Empty(Claims([10, 10, 10, 10, 10, 40, 40, null], 8));
        Assert.Empty(Claims([10, 10, 10, 10, 10, 40, 19, 40], 8));
        Assert.Empty(Claims([11, 11, 11, 11, 11, 40, 20, 40], 8));
        Assert.Empty(Claims([5, 5, 5, 5, 5, 40, 19, 40], 8));
        Assert.IsType<VerifiedScoringBreakout>(Assert.Single(Claims([10, 10, 10, 10, 10, 10, 10, 49], 8)));
    }

    [Fact]
    public void RunRejectsMissingCoverageAndAmbiguousWindowBoundary()
    {
        int?[] scores = [10, 10, 10, 10, 10, 10, 40, 40, 40];
        var (stage, expected) = Stage(scores, 9, true, false, false, 1);
        Assert.Empty(HistoricalBreakouts.FindClaims(stage, "boxes:v1", expected, Start, "0022300009", Reserve));
        Assert.Empty(Claims(scores, 9, inventory: true));
        var rows = scores.Select((points, i) => new ScoringRow($"g{i}", Start.AddDays(i == 6 ? 5 : i),
            10, Reserve, points, $"box:{i}"));
        Assert.Null(ScoringWindow.Measure(rows, "g8")!.Run());
    }

    private static VerifiedScoringBreakout? Discover(int?[] scores, int featured,
        bool omitFirst = false, bool inventory = false, bool sameDay = false,
        int firstDay = 1, int player = Reserve)
    {
        var (staged, expected) = Stage(scores, featured, omitFirst, inventory, sameDay, firstDay);
        return HistoricalBreakouts.Find(staged, "boxes:v1", expected,
            Start.AddDays(firstDay - 1), $"00223{featured:D5}", player);
    }

    private static IReadOnlyList<IScoringClaim> Claims(int?[] scores, int featured,
        bool inventory = false, bool sameDay = false)
    {
        var (staged, expected) = Stage(scores, featured, false, inventory, sameDay, 1);
        return HistoricalBreakouts.FindClaims(staged, "boxes:v1", expected,
            Start, $"00223{featured:D5}", Reserve);
    }

    private static (HistoricalStageResult, HistoricalCoverageExpectations) Stage(
        int?[] scores, int featured, bool omitFirst, bool inventory, bool sameDay, int firstDay, int[]? opponent = null,
        int featuredTeammate = 10, int featuredOpponent = 20)
    {
        var games = new List<HistoricalStageGame>();
        var rows = new List<HistoricalStageAppearance>();
        var schedule = new List<HistoricalExpectedGame>();
        var roster = new List<HistoricalAppearanceKey>();
        for (int i = 1; i <= scores.Length; i++)
        {
            var id = $"00223{i:D5}";
            var day = sameDay && i > featured ? featured : i;
            var date = Start.AddDays(day - 1);
            int team = i == 1 ? 10 : 11;
            var points = scores[i - 1];
            int teammate = i == featured ? featuredTeammate : 10;
            int away = i == featured ? featuredOpponent : 20;
            int awayPoints = opponent?[i - 1] ?? points ?? 10;
            if (day >= firstDay && day <= featured)
            {
                schedule.Add(new(id, date));
                roster.Add(new(id, team, 8));
                roster.Add(new(id, away, 9));
                roster.Add(new(id, away, 12));
                if (points.HasValue) roster.Add(new(id, team, Reserve));
            }
            if (omitFirst && i == 1) continue;
            games.Add(new($"game:{i}", id, Season, date,
                new(team, teammate + (points ?? 0), points.HasValue ? [Reserve, 8] : [8]), new(away, awayPoints + 20, [9, 12])));
            rows.Add(new($"box:{i}", id, Season.League, team,
                new(Reserve, points is int p ? Played(p) : new HistoricalAppearance.DidNotPlay())));
            rows.Add(new($"other:{i}", id, Season.League, team, new(8, Played(teammate))));
            rows.Add(new($"away:{i}", id, Season.League, away, new(9, Played(awayPoints))));
            rows.Add(new($"away-other:{i}", id, Season.League, away, new(12, Played(20))));
        }

        var staged = HistoricalStaging.Stage(games.AsEnumerable().Reverse(), rows,
            new Dictionary<int, HistoricalStageWindow> { [2023] = new(2023, new(Start, Start.AddDays(30))) });
        Assert.Empty(staged.Rejected);
        return (staged, new("schedule:v1", schedule, roster, inventory));
    }

    private static HistoricalAppearance Played(int points) =>
        new HistoricalAppearance.Played(HistoricalField<int>.Recorded(points), default, default);
}
