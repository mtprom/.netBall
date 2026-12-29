using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;

namespace NbaDashboard.Worker.Jobs;

/// <summary>
/// Adds points by period and neutral sites to the last few days' stored finals. Does nothing unless
/// NbaStats:LiveFeed is on. It never changes a game or its box score.
/// </summary>
public class SyncGameFactsJob(NbaStatsClient nba, AppDbContext db, IConfiguration config, ILogger<SyncGameFactsJob> logger)
{
    private const int Days = 3;
    private const int GiveUpAfter = 3;

    public async Task RunAsync(CancellationToken ct = default)
    {
        if (!config.GetValue<bool>("NbaStats:LiveFeed")) return;

        var today = NbaCalendar.Today();
        var failures = 0;
        for (var back = 1; back <= Days; back++)
        {
            var day = today.AddDays(-back);
            var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var end = start.AddDays(1);
            var games = await db.Games.AsNoTracking()
                .Where(g => g.Status == "Final" && g.HomeScore != g.VisitorScore && g.Date >= start && g.Date < end)
                .OrderBy(g => g.Id).ToListAsync(ct);
            var keys = games.Select(g => StoredGameFacts.Key(g.Id)).ToList();
            var rows = await db.SyncStates.Where(s => keys.Contains(s.Key)).ToDictionaryAsync(s => s.Key, ct);
            StoredGameFacts Known(Game g) => StoredGameFacts.Read(rows.GetValueOrDefault(StoredGameFacts.Key(g.Id)), g.HomeScore, g.VisitorScore);
            var lacking = games.Where(g => Known(g) is { Home.Count: 0 } or { NeutralSite: null }).ToList();
            if (lacking.Count == 0) continue;

            var slate = await Try(() => ProviderFeed.ScoreboardAsync(nba, day, ct), $"the scoreboard for {day:yyyy-MM-dd}");
            foreach (var game in lacking)
            {
                // The feed is down or has changed. Leave the rest for tomorrow.
                if (failures >= GiveUpAfter) return;
                var listed = slate?.Games.FirstOrDefault(g => g.Id == game.Id);
                var known = Known(game);
                var source = known.Home.Count > 0 ? null
                    : Matches(listed, game) ? listed
                    : await Try(() => ProviderFeed.SummaryAsync(nba, game.Id, ct), $"the summary of {game.Id}");
                var facts = Matches(source, game) ? new StoredGameFacts(source!.HomePeriods, source.VisitorPeriods, null) : known;
                facts = facts with { NeutralSite = listed?.NeutralSite ?? source?.NeutralSite ?? known.NeutralSite };
                if (facts == known) continue;

                var key = StoredGameFacts.Key(game.Id);
                if (!rows.TryGetValue(key, out var row)) db.SyncStates.Add(row = new SyncState { Key = key });
                row.Value = facts.ToJson();
                row.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }

        static bool Matches(ProviderGame? source, Game game) => source is { Status: ProviderFeed.Final }
            && source.HomeTeamId == game.HomeTeamId && source.VisitorTeamId == game.VisitorTeamId
            && ProviderFeed.AddUp(source.HomePeriods, source.VisitorPeriods, game.HomeScore, game.VisitorScore, over: true);

        async Task<T?> Try<T>(Func<Task<T?>> load, string what) where T : class
        {
            try
            {
                var value = await load();
                failures = value == null ? failures + 1 : 0;
                if (value == null) logger.LogWarning("The NBA returned no readable answer for {What}", what);
                return value;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failures++;
                logger.LogWarning(ex, "Failed to load {What}", what);
                return null;
            }
        }
    }
}
