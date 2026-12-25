using System.Net;
using AutoMapper;
using Hangfire;
using Hangfire.Common;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Tests.Fixtures;
using NbaDashboard.Api.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Worker.Jobs;
using Npgsql;

namespace NbaDashboard.Api.Tests;

public class StartupTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public StartupTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    [Fact]
    public void AutoMapper_ConfigurationIsValid()
    {
        var config = new MapperConfiguration(cfg =>
            cfg.AddProfile<MappingProfile>());

        config.AssertConfigurationIsValid();
    }

    [Fact]
    public async Task DI_GamesEndpointResponds()
    {
        _factory.FakeNbaClient.Setup<object?>(() => null);
        var resp = await _client.GetAsync("/api/games/upcoming");
        // Any non-500 response means the controller and its dependencies resolved
        Assert.NotEqual(HttpStatusCode.InternalServerError, resp.StatusCode);
    }

    [Fact]
    public async Task DI_TeamsEndpointResponds()
    {
        var resp = await _client.GetAsync($"/api/teams/{TestDataSeeder.CelticsId}/matchup/{TestDataSeeder.LakersId}");
        Assert.NotEqual(HttpStatusCode.InternalServerError, resp.StatusCode);
    }

    [Fact]
    public async Task DI_PlayersEndpointResponds()
    {
        var resp = await _client.GetAsync($"/api/players/season-averages?teamIds={TestDataSeeder.CelticsId}");
        Assert.NotEqual(HttpStatusCode.InternalServerError, resp.StatusCode);
    }

    [Fact]
    public void DI_AppDbContextResolves()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.NotNull(db);
    }

    [Fact]
    public void DI_NbaStatsClientResolves()
    {
        using var scope = _factory.Services.CreateScope();
        var client = scope.ServiceProvider.GetRequiredService<NbaStatsClient>();
        Assert.NotNull(client);
    }

    [Fact]
    public void DI_AutoMapperResolves()
    {
        using var scope = _factory.Services.CreateScope();
        var mapper = scope.ServiceProvider.GetRequiredService<IMapper>();
        Assert.NotNull(mapper);
    }

    [Fact]
    public async Task Startup_AppRespondsToRequests()
    {
        var resp = await _client.GetAsync("/api/games/upcoming");

        // Should get a response (not a connection error), any 2xx/4xx is fine
        Assert.NotEqual(HttpStatusCode.InternalServerError, resp.StatusCode);
    }

    [Fact]
    public async Task OtherOrigins_GetNoCorsPermission()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/healthz");
        request.Headers.Add("Origin", "http://some-random-origin.example.com");

        var resp = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.False(resp.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public void FailedMigration_StopsStartup()
    {
        // Nothing listens on port 1, so the migration can't connect.
        using var broken = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseEnvironment("Production")
            .UseSetting("ConnectionStrings:Default", "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2"));

        var error = Record.Exception(() => broken.CreateClient());

        while (error is { InnerException: not null } and not NpgsqlException) error = error.InnerException;
        Assert.IsAssignableFrom<NpgsqlException>(error);
    }

    [Fact]
    public void WorkerSchedule_RegistersEveryNightlyJob()
    {
        var jobs = new RecordingJobManager();

        JobSchedule.Register(jobs);

        Assert.Equal(new[]
        {
            ("sync-box-scores", "0 5 * * *", "America/New_York"),
            ("sync-season-averages", "30 5 * * *", "America/New_York"),
            ("sync-standings", "0 6 * * *", "America/New_York"),
            ("prewarm-scoreboard", "*/15 * * * *", "UTC"),
        }, jobs.Added);
    }

    private sealed class RecordingJobManager : IRecurringJobManager
    {
        public List<(string, string, string)> Added { get; } = [];
        public void AddOrUpdate(string id, Job job, string cron, RecurringJobOptions options) =>
            Added.Add((id, cron, options.TimeZone.Id));
        public void Trigger(string id) => throw new NotSupportedException();
        public void RemoveIfExists(string id) => throw new NotSupportedException();
    }
}
