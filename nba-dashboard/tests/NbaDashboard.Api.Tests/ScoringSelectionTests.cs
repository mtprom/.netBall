using NbaDashboard.Core.Editorial;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class ScoringSelectionTests
{
    [Fact]
    public void EmptySlateHasNoPlacements()
    {
        var selection = ScoringSelection.Select([]);
        Assert.Null(selection.Lead);
        Assert.Empty(selection.Briefs);
        Assert.Empty(selection.EditorPicks);
        Assert.Empty(selection.Library);
        Assert.Empty(selection.Decisions);
    }

    [Fact]
    public void PublicationBoundaryAllowsABriefWithoutForcingALead()
    {
        var selection = ScoringSelection.Select([
            Claim(1, [54, 47, 47, 47, 47], 50),
            Claim(2, [54, 47, 47, 47, 46], 50)
        ]);
        Assert.Null(selection.Lead);
        var brief = Assert.Single(selection.Briefs);
        Assert.Equal(50m, brief.Score.Total);
        Assert.Same(brief, Assert.Single(selection.EditorPicks));
        Assert.Same(brief, Assert.Single(selection.Library));
        Assert.Equal(LeadDecision.BelowLeadThreshold, selection.Decisions[0].LeadReason);
        Assert.Equal(StoryPlacement.BelowPublicationThreshold, selection.Decisions[1].Placement);
        Assert.True(selection.Decisions[1].Candidate.Score.Total < 50m);
    }

    [Fact]
    public void LeadThresholdIsInclusiveAndDoesNotRequireBriefs()
    {
        var selection = ScoringSelection.Select([Claim(1, [24, 20, 20, 20, 20], 40)]);
        Assert.Equal(75m, selection.Lead!.Score.Total);
        Assert.Empty(selection.Briefs);
        Assert.Equal(LeadDecision.HighestQualifyingScore, Assert.Single(selection.Decisions).LeadReason);
        Assert.Null(ScoringSelection.Select([Claim(1, [25, 20, 20, 20, 20], 40)]).Lead);
    }

    [Fact]
    public void UnfilledLeadDoesNotCreateAThirdBrief()
    {
        var claims = Enumerable.Range(1, 3).Select(id => Claim(id, [54, 47, 47, 47, 46], 50));
        var selection = ScoringSelection.Select(claims);
        Assert.Null(selection.Lead);
        Assert.Equal(2, selection.Briefs.Count);
        Assert.Equal(3, selection.EditorPicks.Count);
        Assert.Equal(StoryPlacement.ShortlistOnly, selection.Decisions[2].Placement);
        Assert.All(selection.Decisions, d => Assert.Equal(LeadDecision.BelowLeadThreshold, d.LeadReason));
    }

    [Fact]
    public void CrowdedTiedSlateKeepsEveryStoryBeyondBothCaps()
    {
        var claims = Enumerable.Range(1, 12).Select(id => Claim(id, [17, 0, 4, 5, 4], 39));
        var selection = ScoringSelection.Select(claims.Reverse());
        Assert.Equal("scoring:game01:1", selection.Lead!.Story.StoryId);
        Assert.Equal(new[] { 2, 3 }, selection.Briefs.Select(s => s.Evidence.Featured.PlayerId));
        Assert.Equal(Enumerable.Range(1, 10), selection.EditorPicks.Select(s => s.Evidence.Featured.PlayerId));
        Assert.Equal(Enumerable.Range(1, 12), selection.Library.Select(s => s.Evidence.Featured.PlayerId));
        Assert.All(selection.Decisions.Skip(1), d => Assert.Equal(LeadDecision.Outranked, d.LeadReason));
        Assert.All(selection.Decisions.Skip(3).Take(7), d => Assert.Equal(StoryPlacement.ShortlistOnly, d.Placement));
        Assert.All(selection.Decisions.Skip(10), d => Assert.Equal(StoryPlacement.LibraryOnly, d.Placement));
    }

    private sealed record TestClaim(ScoringWindow Window, ScoringContext Context) : IScoringClaim
    {
        public ScoringRow Featured => Window.Featured;
        public string ClaimKey => Window.QualifiesForVolume ? "volume" : "breakout";
    }

    private static IScoringClaim Claim(int id, int[] prior, int points)
    {
        var date = new DateOnly(2023, 12, 10);
        var game = $"game{id:D2}";
        var rows = prior.Select((p, i) => new ScoringRow($"prior{id}-{i}", date.AddDays(i - prior.Length),
            id, id, p, $"box{id}-{i}")).Append(new(game, date, id, id, points, $"box{id}"));
        var window = ScoringWindow.Measure(rows, game)!;
        return new TestClaim(window, new(new(game, date, id, 100, id + 20, 120, game), []));
    }
}
