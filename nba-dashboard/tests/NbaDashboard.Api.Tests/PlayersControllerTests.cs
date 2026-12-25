using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Tests.Fixtures;
using NbaDashboard.Api.Tests.Helpers;
using NbaDashboard.Infrastructure.Data;

namespace NbaDashboard.Api.Tests;

public class PlayersControllerTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly HttpClient _client;

    public PlayersControllerTests(TestWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        TestDataSeeder.UseCurrentSeason(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    [Fact]
    public async Task GetSeasonAverages_ValidTeamIds_ReturnsFilteredPlayers()
    {
        var resp = await _client.GetAsync(
            $"/api/players/season-averages?teamIds={TestDataSeeder.CelticsId}");

        resp.EnsureSuccessStatusCode();
        var result = await resp.Content.ReadFromJsonAsync<Dictionary<int, PlayerSeasonAvgDto>>();

        Assert.NotNull(result);
        Assert.Equal(2, result.Count);
        Assert.True(result.ContainsKey(1628369)); // Tatum
        Assert.True(result.ContainsKey(1627759)); // Brown

        var tatum = result[1628369];
        Assert.Equal("Jayson Tatum", tatum.PlayerName);
        Assert.Equal("SF", tatum.Position);
        Assert.Equal("0", tatum.JerseyNumber);
        Assert.Equal(58, tatum.GamesPlayed);
        Assert.Equal(27.1m, tatum.PtsAvg);
    }

    [Fact]
    public async Task GetSeasonAverages_MultipleTeamIds_ReturnsBothTeams()
    {
        var resp = await _client.GetAsync(
            $"/api/players/season-averages?teamIds={TestDataSeeder.CelticsId},{TestDataSeeder.LakersId}");

        resp.EnsureSuccessStatusCode();
        var result = await resp.Content.ReadFromJsonAsync<Dictionary<int, PlayerSeasonAvgDto>>();

        Assert.NotNull(result);
        Assert.Equal(4, result.Count);
        Assert.True(result.ContainsKey(2544)); // LeBron
        Assert.True(result.ContainsKey(203076)); // AD
    }

    [Fact]
    public async Task GetSeasonAverages_MissingTeamIds_ReturnsBadRequest()
    {
        var resp = await _client.GetAsync("/api/players/season-averages");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task GetSeasonAverages_InvalidTeamIds_ReturnsBadRequest()
    {
        var tooMany = string.Join(',', Enumerable.Range(1, 31));
        foreach (var ids in new[] { "abc", "1610612738,abc", ",", tooMany })
            Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync($"/api/players/season-averages?teamIds={ids}")).StatusCode);
    }

    [Fact]
    public async Task GetSeasonAverages_RepeatedTeamIdsCountOnce()
    {
        var repeated = string.Join(',', Enumerable.Repeat(TestDataSeeder.CelticsId, 40));
        var resp = await _client.GetAsync($"/api/players/season-averages?teamIds={repeated}");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
    }

    [Theory]
    [InlineData(60, HttpStatusCode.OK)]
    [InlineData(61, HttpStatusCode.BadRequest)]
    public async Task Search_LimitsLength(int length, HttpStatusCode expected) =>
        Assert.Equal(expected, (await _client.GetAsync($"/api/players/search?query={new string('a', length)}")).StatusCode);

    [Theory]
    [InlineData("/api/players/history?playerId=1628369&fromSeason=1")]
    [InlineData("/api/players/history?playerId=1628369&toSeason=9999")]
    [InlineData("/api/history?fromSeason=-2000000000&toSeason=2025")]
    [InlineData("/api/history?toSeason=2000000000")]
    public async Task SeasonRanges_OutsideTheNba_AreRejected(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(url)).StatusCode);
}
