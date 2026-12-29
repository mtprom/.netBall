using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public class ScoringHighTests
{
    [Theory]
    [InlineData(53, 30, null)]
    [InlineData(54, 30, "nearly doubled")]
    [InlineData(59, 30, "nearly doubled")]
    [InlineData(60, 30, "doubled")]
    [InlineData(61, 30, "more than doubled")]
    [InlineData(55, 31, null)]
    [InlineData(56, 31, "nearly doubled")]
    [InlineData(20, 0, null)]
    public void ExactThresholdsNameTheLeap(int points, int previous, string? expected) =>
        Assert.Equal(expected, ScoringHigh.Leap(points, previous));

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
