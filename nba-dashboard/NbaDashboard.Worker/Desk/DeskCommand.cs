using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Jobs;

namespace NbaDashboard.Worker.Desk;

public static class DeskCommand
{
    private static DateTime Now() => TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "America/Chicago");

    public static async Task<int> Run(string[] args)
    {
        try
        {
            if (args is ["demo"] or ["demo", _]) return Print(DeskDemo.Run(args.ElementAtOrDefault(1)));
            if (args is ["demo" or "contract", ..])
            {
                if (args is not [_, var day, var scenario] || scenario is not ("complete" or "incomplete") ||
                    !DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                    date == DateOnly.MinValue)
                    throw new InvalidOperationException($"Use desk {args[0]} YYYY-MM-DD complete|incomplete with a valid preceding day.");
                if (args[0] == "contract") return Print(DailyExample.Build(date, scenario == "incomplete"));
                return Print(DeskDemo.Run(date, incomplete: scenario == "incomplete"));
            }

            var today = DateOnly.FromDateTime(Now());
            var root = Environment.GetEnvironmentVariable("DESK_DIR") ?? "/desk";
            var store = new EditionStore(root);
            if (args is ["telegram"] or ["telegram-id"])
                return await TelegramDesk.Start(root, Now, args[0] == "telegram-id");
            if (args is ["show"]) return Print(store.Read(today) ?? throw new InvalidOperationException("No draft today."));
            if (args is ["choose", var version, var action]) return Print(store.Choose(Now(), version, action));
            if (args is not (["coverage"] or ["tick"] or ["sync-yesterday"] or ["audit" or "repair-season" or "replay", _]))
                throw new InvalidOperationException("desk demo | coverage | audit YEAR | repair-season YEAR | sync-yesterday | tick | replay YYYY-MM-DD | show | choose VERSION A|B|C|hold|reset");

            var conn = Environment.GetEnvironmentVariable("ConnectionStrings__Default")
                ?? throw new InvalidOperationException("Missing database configuration.");
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(conn).Options);
            if (args[0] == "coverage") return Print(await Coverage(db));

            using var http = new HttpClient();
            var nba = new NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance);
            if (args[0] == "replay")
            {
                if (!DateOnly.TryParseExact(args[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var past) ||
                    past >= today)
                    throw new InvalidOperationException("Use desk replay YYYY-MM-DD with a past edition date.");
                return Print(await SeasonDesk.Replay(db, await SeasonDesk.Log(nba, past.AddDays(-1)), past));
            }
            if (args.Length == 2)
            {
                var current = today.Month >= 10 ? today.Year : today.Year - 1;
                if (!int.TryParse(args[1], out var year) || year < 1946 || year > current)
                    throw new InvalidOperationException("Expected a past or current season start year.");
                var job = new SyncBoxScoresJob(nba, db, NullLogger<SyncBoxScoresJob>.Instance);
                var audit = args[0] == "audit" ? await job.InspectSeasonAsync(year) : await job.RunForSeasonAsync(year);
                Print(audit);
                return audit.IsComplete ? 0 : 2;
            }

            var yesterday = today.AddDays(-1);
            if (args[0] == "sync-yesterday")
            {
                using var logs = LoggerFactory.Create(b => b.AddSimpleConsole());
                await new SyncBoxScoresJob(nba, db, logs.CreateLogger<SyncBoxScoresJob>()).RunAsync(yesterday);
                return Print(new { attempted = yesterday, verify = "desk tick" });
            }

            if (store.Read(today) is { Status: "published" } done) return Print(done);
            if (Now().TimeOfDay < new TimeSpan(6, 30, 0) || Now().Hour >= 9)
                throw new InvalidOperationException("Outside 06:30–09:00 Chicago window.");
            var board = await nba.GetAsync<ScoreboardV2Response>("scoreboardv2", new()
            {
                ["GameDate"] = yesterday.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
                ["LeagueID"] = "00", ["DayOffset"] = "0"
            });
            var finals = ParseBoard(board, yesterday);
            var games = await SeasonDesk.Slate(db, yesterday);
            var season = await SeasonDesk.Latest(nba, db, yesterday, finals, root);
            var list = EditionStore.KeepChoice(store.Read(today), MorningPaper.Select(today, finals, games, season),
                MorningPaper.Select(today, finals, games));
            return Print(store.Tick(Now(), list));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Desk stopped ({ex.GetType().Name}). " +
                (ex is InvalidOperationException or InvalidDataException ? ex.Message : "Check service connectivity and input format."));
            return 1;
        }
    }

    private static int Print(object result)
    {
        Console.WriteLine(JsonSerializer.Serialize(result, EditionStore.Json));
        return 0;
    }

    public static async Task<object> Coverage(AppDbContext db)
    {
        var seasons = await db.Games.Where(g => !g.Postseason)
            .GroupBy(g => g.Season.Year).OrderByDescending(g => g.Key)
            .Select(g => new { year = g.Key, stored = g.Count(), latest = g.Max(x => x.Date),
                suspect = g.Count(x => x.Status != "Final" || x.HomeScore <= 0 || x.VisitorScore <= 0 ||
                    x.HomeScore == x.VisitorScore || !x.PlayerGameStats.Any() ||
                    x.PlayerGameStats.Count != x.PlayerGameAdvanced.Count) }).ToListAsync();
        var cursors = await db.SyncStates.Where(s => s.Key.StartsWith("backfill_season_"))
            .OrderBy(s => s.Key).Select(s => new { s.Key, s.UpdatedAt }).ToListAsync();
        var retries = await db.SyncStates.CountAsync(s => s.Key.StartsWith("boxscore_retry_"));
        return new { seasons, cursors, retries, note = "Local inventory only. Compare with worker season audits for missing games." };
    }

    public static FinalScore[] ParseBoard(ScoreboardV2Response? board, DateOnly date)
    {
        ScoreboardResultSet Set(string name) => board?.ResultSets.SingleOrDefault(s => s.Name == name)
            ?? throw new InvalidDataException($"Missing scoreboard {name}.");
        static string Cell(ScoreboardResultSet set, List<JsonElement> row, string column)
        {
            var i = set.Headers.IndexOf(column);
            if (i < 0 || i >= row.Count) throw new InvalidDataException($"Missing {column}.");
            return row[i].ToString();
        }

        var games = Set("GameHeader");
        var scores = Set("LineScore");
        return games.RowSet.Select(row =>
        {
            string Field(string name) => Cell(games, row, name);
            if (Field("GAME_STATUS_ID") != "3" ||
                Field("GAME_DATE_EST").Split('T')[0] != date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                throw new InvalidDataException("Scoreboard has unfinished or wrong-date games. Retry later.");
            var id = Field("GAME_ID");
            int Points(int team)
            {
                var line = scores.RowSet.Single(r => Cell(scores, r, "GAME_ID") == id &&
                    Cell(scores, r, "TEAM_ID") == team.ToString(CultureInfo.InvariantCulture));
                return int.Parse(Cell(scores, line, "PTS"), CultureInfo.InvariantCulture);
            }
            var home = int.Parse(Field("HOME_TEAM_ID"), CultureInfo.InvariantCulture);
            var away = int.Parse(Field("VISITOR_TEAM_ID"), CultureInfo.InvariantCulture);
            return new FinalScore(id, home, Points(home), away, Points(away));
        }).ToArray();
    }
}
