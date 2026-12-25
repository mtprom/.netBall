using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Tests.Fixtures;
using NbaDashboard.Api.Tests.Helpers;
using NbaDashboard.Core.Entities;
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
    public async Task GetSeasonAverages_TradedPlayer_AppearsOnceUnderTheNewTeam()
    {
        using var factory = new TestWebApplicationFactory();
        var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            TestDataSeeder.UseCurrentSeason(db);
            var seasonId = db.PlayerSeasonStats.First(s => s.PlayerId == 1628369).SeasonId;
            db.PlayerSeasonStats.Add(new PlayerSeasonStats
            {
                PlayerId = 1628369, SeasonId = seasonId, TeamId = TestDataSeeder.LakersId, GamesPlayed = 20, PtsAvg = 12m,
                UpdatedAt = DateTime.UtcNow.AddDays(-40),
            });
            db.SaveChanges();
        }

        var both = await client.GetFromJsonAsync<Dictionary<int, PlayerSeasonAvgDto>>(
            $"/api/players/season-averages?teamIds={TestDataSeeder.CelticsId},{TestDataSeeder.LakersId}");
        var old = await client.GetFromJsonAsync<Dictionary<int, PlayerSeasonAvgDto>>(
            $"/api/players/season-averages?teamIds={TestDataSeeder.LakersId}");

        Assert.Equal(27.1m, both![1628369].PtsAvg);
        Assert.DoesNotContain(1628369, old!.Keys);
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

    [Fact]
    public async Task ArbitraryInputDoesNotFillTheCache()
    {
        using var factory = new TestWebApplicationFactory();
        using (var scope = factory.Services.CreateScope())
            TestDataSeeder.UseCurrentSeason(scope.ServiceProvider.GetRequiredService<AppDbContext>());
        var client = factory.CreateClient();
        var cache = (MemoryCache)factory.Services.GetRequiredService<IMemoryCache>();
        foreach (var id in new[] { 1, 2, 3, TestDataSeeder.CelticsId })
        {
            (await client.GetAsync($"/api/players/season-averages?teamIds={id}")).EnsureSuccessStatusCode();
            (await client.GetAsync($"/api/teams/season-averages?teamIds={id}")).EnsureSuccessStatusCode();
            if (id < 4) (await client.GetAsync($"/api/history?teamId={id}")).EnsureSuccessStatusCode();
            Assert.Equal("[]", await client.GetStringAsync($"/api/players/search?query={new string('a', 60 + id % 4)}"));
        }
        // The league's player averages and its team averages.
        Assert.Equal(2, cache.Count);
        var lakers = await client.GetFromJsonAsync<Dictionary<int, PlayerSeasonAvgDto>>($"/api/players/season-averages?teamIds={TestDataSeeder.LakersId}");
        Assert.Equal([2544, 203076], lakers!.Keys.Order());
    }

    [Theory]
    [InlineData("/api/players/history?playerId=1628369&fromSeason=1")]
    [InlineData("/api/players/history?playerId=1628369&toSeason=9999")]
    [InlineData("/api/history?fromSeason=-2000000000&toSeason=2025")]
    [InlineData("/api/history?toSeason=2000000000")]
    public async Task SeasonRanges_OutsideTheNba_AreRejected(string url) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync(url)).StatusCode);
}
