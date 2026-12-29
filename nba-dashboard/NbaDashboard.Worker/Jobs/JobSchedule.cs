using Hangfire;

namespace NbaDashboard.Worker.Jobs;

public static class JobSchedule
{
    // Late West Coast games can end after 1 AM Eastern, and the Daily desk starts at 6 AM Chicago time
    // (7 AM Eastern). Eastern time keeps both gaps the same all year.
    public static void Register(IRecurringJobManager jobs)
    {
        var eastern = new RecurringJobOptions { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York") };

        jobs.AddOrUpdate<SyncBoxScoresJob>(
            "sync-box-scores", job => job.RunAsync(null, CancellationToken.None), "0 5 * * *", eastern);
        jobs.AddOrUpdate<SyncSeasonAveragesJob>(
            "sync-season-averages", job => job.SyncCurrentSeasonAsync(CancellationToken.None), "30 5 * * *", eastern);
        jobs.AddOrUpdate<SyncStandingsJob>(
            "sync-standings", job => job.RunAsync(CancellationToken.None), "0 6 * * *", eastern);
        jobs.AddOrUpdate<SyncGameFactsJob>(
            "sync-game-facts", job => job.RunAsync(CancellationToken.None), "30 6 * * *", eastern);
        jobs.AddOrUpdate<PreWarmScoreboardJob>(
            "prewarm-scoreboard", job => job.RunAsync(CancellationToken.None), "*/15 * * * *", new RecurringJobOptions());
    }
}
