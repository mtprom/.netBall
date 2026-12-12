using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public class ScoringHighTests
{
    [Theory]
    [InlineData(53, 30, "Sam scored 53 points, beating his previous high of 30 by 23.")]
    [InlineData(54, 30, "Sam nearly doubled his previous high, jumping from 30 to 54 points.")]
    [InlineData(59, 30, "Sam nearly doubled his previous high, jumping from 30 to 59 points.")]
    [InlineData(60, 30, "Sam doubled his previous high, jumping from 30 to 60 points.")]
    [InlineData(61, 30, "Sam more than doubled his previous high, jumping from 30 to 61 points.")]
    [InlineData(55, 31, "Sam scored 55 points, beating his previous high of 31 by 24.")]
    [InlineData(56, 31, "Sam nearly doubled his previous high, jumping from 31 to 56 points.")]
    public void ExactThresholdsKeepBothNumbers(int points, int prior, string expected) =>
        Assert.Equal(expected, ScoringHigh.Describe("Sam", points, prior, verified: true));

    [Theory]
    [InlineData(54, 30, false)]
    [InlineData(54, null, true)]
    [InlineData(54, 0, true)]
    [InlineData(54, -1, true)]
    [InlineData(30, 30, true)]
    [InlineData(29, 30, true)]
    public void RequiresVerifiedPositiveBaselineAndNewHigh(int points, int? prior, bool verified) =>
        Assert.Null(ScoringHigh.Describe("Sam", points, prior, verified));

    [Theory]
    [InlineData(null, "Sam Rivers nearly doubled his previous high, jumping from 30 to 54 points.")]
    [InlineData("A", "Sam Rivers nearly doubled his previous high, jumping from 30 to 54 points.")]
    [InlineData("B", null)]
    [InlineData("C", null)]
    [InlineData("hold", null)]
    public void DemoTaglineBelongsOnlyToTheFeaturedScorer(string? choice, string? expected)
    {
        var edition = JsonSerializer.SerializeToElement(DeskDemo.Run(choice), EditionStore.Json);
        Assert.True(edition.GetProperty("synthetic").GetBoolean());
        Assert.Equal(choice == "hold" ? "held" : "published", edition.GetProperty("status").GetString());
        var lead = edition.GetProperty("lead");
        if (choice == "hold")
            Assert.Equal(JsonValueKind.Null, lead.ValueKind);
        else if (expected != null)
        {
            Assert.Equal("002demo001", lead.GetProperty("gameId").GetString());
            Assert.Equal(10, lead.GetProperty("playerId").GetInt32());
            Assert.Equal(54, lead.GetProperty("points").GetInt32());
        }
        else
            Assert.Equal(choice == "B" ? "002demo002" : "002demo003", lead.GetProperty("gameId").GetString());
        Assert.Equal(expected, edition.GetProperty("tagline").GetString());
        Assert.Equal(expected, edition.GetProperty("draft").GetProperty("tagline").GetString());
    }
}
