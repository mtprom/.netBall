using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Worker.Jobs;

System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

// Desk commands, including the Telegram listener, bypass Hangfire and startup ingestion.
if (args.Length > 0 && args[0] == "desk")
{
    Environment.ExitCode = await NbaDashboard.Worker.Desk.DeskCommand.Run(args[1..]);
    return;
}

var builder = Host.CreateDefaultBuilder(args);

builder.ConfigureServices((context, services) =>
{
    var connStr = context.Configuration.GetConnectionString("Default")!;

    services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connStr));

    services.AddHttpClient<NbaStatsClient>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(15);
    }).ConfigurePrimaryHttpMessageHandler(() =>
    {
        var handler = new HttpClientHandler();
        NbaStatsHeaders.ConfigureHandler(handler);
        return handler;
    });

    services.AddScoped<SyncBoxScoresJob>();
    services.AddScoped<HistoricalBackfillJob>();
    services.AddScoped<SyncSeasonAveragesJob>();
    services.AddScoped<SyncStandingsJob>();
    services.AddScoped<PreWarmScoreboardJob>();
    services.AddScoped<SyncGameFactsJob>();

    services.AddHangfire(config => config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(c => c.UseNpgsqlConnection(connStr)));

    services.AddHangfireServer();
});

var host = builder.Build();

// One-off catch-up after an outage. Can take hours, so it only runs when asked for and then exits.
// Hangfire never starts here. Completed seasons and stored games are skipped, so it can be rerun.
if (args is ["backfill"])
{
    using var scope = host.Services.CreateScope();

    // Standings first so season comparisons have team metrics, averages last because they need player rows.
    await scope.ServiceProvider.GetRequiredService<SyncStandingsJob>().RunBackfillRangeAsync();
    await scope.ServiceProvider.GetRequiredService<HistoricalBackfillJob>().RunAsync();
    await scope.ServiceProvider.GetRequiredService<SyncSeasonAveragesJob>().RunAsync();
    return;
}
// Two NBA requests, nothing written. See ops/LIVE-FEED.md.
if (args is ["feed-check", var checkDay, var checkGame])
{
    using var scope = host.Services.CreateScope();
    Environment.ExitCode = await FeedCheck.Run(scope.ServiceProvider.GetRequiredService<NbaStatsClient>(), checkDay, checkGame, Console.Out);
    return;
}
if (args.Length > 0)
{
    Console.Error.WriteLine("Expected no arguments, backfill, feed-check DATE GAME_ID or desk.");
    Environment.ExitCode = 64;
    return;
}

// The static RecurringJob class throws until the host has started, so use the registered manager.
JobSchedule.Register(host.Services.GetRequiredService<IRecurringJobManager>());
host.Run();
