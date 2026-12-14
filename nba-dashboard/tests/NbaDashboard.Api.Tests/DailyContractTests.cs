using System.Globalization;
using System.Text.Json;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public class DailyContractTests
{
    private static readonly DateOnly Day = new(2024, 3, 1);

    [Fact]
    public void MissingAdvancedRowPreservesIndependentScoresWithoutInventingAStory()
    {
        var full = DailyExample.Build(Day, false);
        var limited = DailyExample.Build(Day, true);
        Assert.Equal("complete", full.Status);
        Assert.Null(full.Reason);
        Assert.Equal("limited", limited.Status);
        Assert.NotNull(limited.Reason);
        Assert.Empty(limited.Stories);
        Assert.Equal(full.EditionId, limited.EditionId);
        Assert.NotEqual(full.RevisionId, limited.RevisionId);
        Assert.NotEqual(full.Source.SnapshotId, limited.Source.SnapshotId);
        Assert.Equal(3, limited.Results.Length);
        Assert.Equal(full.Results.Select(r => r with { SnapshotId = limited.Source.SnapshotId }), limited.Results);
        Assert.All(limited.Results, r => Assert.Equal("verified", r.ProofStatus));
        Assert.All(full.Coverage, field =>
        {
            Assert.Equal(field.Expected, field.Observed);
            Assert.Equal(full.ProviderDate, field.VerifiedFrom);
            Assert.Empty(field.Gaps);
        });
        var advanced = limited.Coverage.Single(x => x.Field == "advancedRow");
        Assert.Equal(30, advanced.Expected);
        Assert.Equal(29, advanced.Observed);
        Assert.Null(advanced.VerifiedFrom);
        var gap = Assert.Single(advanced.Gaps);
        Assert.Equal(("002demo002", 3, 30, "unknown"), (gap.GameId, gap.TeamId, gap.PlayerId, gap.State));
        Assert.Equal(30, limited.Coverage.Single(x => x.Field == "playerPoints").Observed);
    }

    [Fact]
    public void ClaimsLinkTheScorerOrWinningTeamToFrozenEvidence()
    {
        var issue = DailyExample.Build(Day, false);
        Assert.Equal(new[] { "share", "scoring", "finish" }, issue.Stories.Select(s => s.Claim.Predicate));
        Assert.Equal(new[] { 54, 51, 1 }, issue.Stories.Select(s => s.Claim.Value));
        Assert.Equal(new int?[] { 10, 30, null }, issue.Stories.Select(s => s.Claim.Evidence.PlayerId));
        Assert.Equal(new int?[] { 48, 65, null }, issue.Stories.Select(s => s.Claim.Evidence.TeammatePoints));
        Assert.Equal(6, issue.Stories.Last().Claim.Evidence.TeamId);
        Assert.All(issue.Stories, s =>
        {
            var claim = s.Claim;
            Assert.Equal("points", claim.Unit);
            Assert.Equal("verified", claim.ProofStatus);
            Assert.Equal(issue.Source.SnapshotId, claim.Evidence.SnapshotId);
            Assert.Single(issue.Results, r => r.GameId == claim.Evidence.GameId);
            Assert.NotEqual(s.StoryId, s.RevisionId);
            Assert.NotEqual(s.RevisionId, claim.ProofFingerprint);
        });
        Assert.Equal(3, issue.Stories.Select(s => s.StoryId).Distinct().Count());
        Assert.NotEqual(issue.Stories[0].StoryId, DailyExample.Build(Day.AddDays(1), false).Stories[0].StoryId);
    }

    [Theory]
    [InlineData(3, 10, 12, true)]
    [InlineData(11, 3, 13, false)]
    public void ChicagoCutoffAndWireFormatAreReproducible(int month, int day, int hour, bool incomplete)
    {
        var date = new DateOnly(2024, month, day);
        var issue = DailyExample.Build(date, incomplete);
        Assert.Equal(date.AddDays(-1), issue.ProviderDate);
        Assert.Equal(new DateTimeOffset(2024, month, day, hour, 0, 0, TimeSpan.Zero), issue.Cutoff);
        Assert.True(issue.Source.AvailableAt <= issue.Cutoff);
        var wire = JsonSerializer.SerializeToElement(issue, EditionStore.Json);
        Assert.Equal(1, wire.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("reconstructed", wire.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, wire.GetProperty("publishedAt").ValueKind);
        Assert.False(wire.TryGetProperty("draft", out _));
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal(wire.GetRawText(), JsonSerializer.Serialize(DailyExample.Build(date, incomplete), EditionStore.Json));
        }
        finally { CultureInfo.CurrentCulture = original; }
    }
}
