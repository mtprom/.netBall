using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Internal;
using NbaDashboard.Api.Controllers;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Tests.Fixtures;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Api.Tests;

/// <summary>How long today's scoreboard is kept, and what a failed check looks like.</summary>
public sealed class ScoreboardCacheTests : IDisposable
{
    private const string Url = "/api/games/upcoming";
    private readonly Clock _clock = new();
    private readonly TestWebApplicationFactory _factory = new();
    private readonly WebApplicationFactory<Program> _host;
    private readonly HttpClient _client;

    public ScoreboardCacheTests()
    {
        _host = _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.Configure<MemoryCacheOptions>(o => o.Clock = _clock)));
        _client = _host.CreateClient();
    }

    public void Dispose()
    {
        _host.Dispose();
        _factory.Dispose();
    }

    private sealed class Clock : ISystemClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
    }

    private static ScoreboardV2Response NoGames() => new() { ResultSets = [new() { Name = "GameHeader", Headers = ["GAME_ID"], RowSet = [] }] };

    private async Task Save(DateTime fetched, string payload)
    {
        using var scope = _host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.CachedScoreboards.Add(new CachedScoreboard { Date = NbaCalendar.Today(), PayloadJson = payload, FetchedAt = fetched });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task SteadyVisitsDoNotKeepAnOldScoreboardAlive()
    {
        _factory.FakeNbaClient.Setup(NoGames);
        await _client.GetAsync(Url);
        _clock.UtcNow += TimeSpan.FromMinutes(20);
        await _client.GetAsync(Url);
        Assert.Equal(1, _factory.FakeNbaClient.CallCount);

        _clock.UtcNow += TimeSpan.FromMinutes(11);
        await _client.GetAsync(Url);
        Assert.Equal(2, _factory.FakeNbaClient.CallCount);
    }

    [Fact]
    public async Task ASavedScoreboardAgesFromWhenItWasFetched()
    {
        await Save(DateTime.UtcNow.AddMinutes(-15), JsonSerializer.Serialize(NoGames()));
        _factory.FakeNbaClient.Setup(NoGames);
        await _client.GetAsync(Url);
        Assert.Equal(0, _factory.FakeNbaClient.CallCount);

        using (var scope = _host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.CachedScoreboards.RemoveRange(db.CachedScoreboards);
            await db.SaveChangesAsync();
        }
        _clock.UtcNow += TimeSpan.FromMinutes(16);
        await _client.GetAsync(Url);
        Assert.Equal(1, _factory.FakeNbaClient.CallCount);
    }

    [Fact]
    public async Task YesterdaysCachedGamesAreNotServedToday()
    {
        _factory.FakeNbaClient.Setup(NoGames);
        _host.Services.GetRequiredService<IMemoryCache>()
            .Set(GamesController.ScoreboardKey(NbaCalendar.Today().AddDays(-1)), new List<UpcomingGameDto> { new() });

        Assert.Equal("[]", await _client.GetStringAsync(Url));
        Assert.Equal(1, _factory.FakeNbaClient.CallCount);
    }

    [Fact]
    public async Task AnUnreadableAnswerIsUnavailableAndIsNotKept()
    {
        await Save(DateTime.UtcNow, "not json");
        _factory.FakeNbaClient.Setup(() => new ScoreboardV2Response { ResultSets = [] });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(Url)).StatusCode);

        _factory.FakeNbaClient.Setup(NoGames);
        Assert.Equal("[]", await _client.GetStringAsync(Url));
    }

    [Fact]
    public async Task ListedGamesWithUnknownTeamsAreNotAnEmptyDay()
    {
        static JsonElement Cell(object value) => JsonSerializer.SerializeToElement(value);
        _factory.FakeNbaClient.Setup(() => new ScoreboardV2Response
        {
            ResultSets =
            [
                new()
                {
                    Name = "GameHeader",
                    Headers = ["GAME_ID", "GAME_STATUS_TEXT", "HOME_TEAM_ID", "VISITOR_TEAM_ID"],
                    RowSet = [[Cell("0022600001"), Cell("7:30 pm ET"), Cell(1), Cell(2)]],
                },
            ],
        });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await _client.GetAsync(Url)).StatusCode);
    }
}
