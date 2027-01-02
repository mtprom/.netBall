using NbaDashboard.Worker.Desk;
using Xunit;
using static NbaDashboard.Worker.Desk.ArchiveReplay;

namespace NbaDashboard.Api.Tests;

public class ArchiveReplayTests
{
    private static readonly Box Game = new("0022300020", true, 1, 2, 100, 95, "Blue", "Gold", "Lake", "Hill", "LAK", "HIL",
        Enumerable.Range(1, 10).Select(i => new Line(i, $"Player {i}", i<=5 ? 1 : 2, i==1 ? 60 : i<=5 ? 10 : 19, 48, true)).ToArray());

    [Fact]
    public void UsesBoxScoresAndNamesItsOwnSources()
    {
        var issue = Build(new(new(2024,2,29),true,[Game]));
        Assert.Equal(new DateOnly(2024,3,1),issue.Edition);
        Assert.True(issue.Reconstructed);
        Assert.Contains("60",Assert.Single(issue.Stories).Headline);
        Assert.Contains("Moore",issue.Stories[0].Sources.Single());
        Assert.DoesNotContain("season player log",issue.Stories[0].Sources.Single());
    }

    [Fact]
    public void NeverSilentlySkipsOneGameOrPublishesUnprovenMinutes()
    {
        var rows = Game.Players!;
        Box[] invalid = [Game with { Ready=false }, Game with { Id="0062300020" }, Game with { Home=101 },
            Game with { Players=[rows[0] with { Minutes=null },..rows.Skip(1)] },
            Game with { Players=[rows[0] with { Advanced=false },..rows.Skip(1)] }];
        foreach (var box in invalid)
        {
            var issue = Build(new(new(2024,2,29),true,[box]));
            Assert.Empty(issue.Stories);
            Assert.Equal("limited",issue.Status);
            Assert.DoesNotContain("morning cutoff",issue.Reason);
        }
        Assert.Empty(Build(new(new(2024,2,29),false,[Game])).Stories);
        Assert.Empty(Build(new(new(2024,2,29),true,[Game,Game])).Stories);
        Assert.Empty(Build(new(new(2024,2,29),true,[])).Stories);
    }
}
