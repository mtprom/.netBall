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

    public static Task<int> Run(string[] args) => Run(args, scheduled: false);

    private static async Task<int> Run(string[] args, bool scheduled)
    {
        try
        {
            if (args is ["archive-preview"])
            {
                ArchiveReplay.Run(Console.In, Console.Out);
                return 0;
            }
            if (args is ["demo"] or ["demo", _]) return Print(DeskDemo.Run(args.ElementAtOrDefault(1)));
            if (args is ["demo", ..])
            {
                if (args is not [_, var day, var scenario] || scenario is not ("complete" or "incomplete") ||
                    !DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                    date == DateOnly.MinValue)
                    throw new InvalidOperationException("Use desk demo YYYY-MM-DD complete|incomplete with a valid preceding day.");
                return Print(DeskDemo.Run(date, incomplete: scenario == "incomplete"));
            }

            if (args is ["demo-cards", var folder]) return DeskDemo.Cards(folder);

            var today = DateOnly.FromDateTime(Now());
            var root = Environment.GetEnvironmentVariable("DESK_DIR") ?? "/desk";
            var store = new EditionStore(root, EditionSource.Nba);
            if (args is ["telegram"] or ["telegram-id"])
                return await TelegramDesk.Start(root, Now, args[0] == "telegram-id");
            if (args is ["morning"])
                return await MorningSchedule.Run(root, Now, command => Run([command], scheduled: true));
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
                return Print(await SeasonDesk.Replay(db, await SeasonDesk.Log(nba, past.AddDays(-1)), past, EditionSource.Nba, root));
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
                // A slow provider must leave the run time to publish, and the next run its turn. From 8:30 there
                // is less of both.
                var time = Now().TimeOfDay;
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(time >= EditionStore.LastCall && time.Hours < 9 ? 5 : 11));
                await new SyncBoxScoresJob(nba, db, logs.CreateLogger<SyncBoxScoresJob>()).RefreshAsync(yesterday, limit.Token);
                // A past season arriving after the first draft would turn a season high into a career high
                // and hold the paper, so once there is a draft it waits for tomorrow.
                var drafting = time >= new TimeSpan(6, 30, 0) && time.Hours < 9;
                int? missing = store.Read(today) == null && !drafting ? await SeasonDesk.KeepPastLogs(nba, yesterday, root) : null;
                return Print(new { attempted = yesterday, pastSeasonsMissing = missing, verify = "desk tick" });
            }

            if (store.Read(today) is { Status: "published" } done) return Print(done);
            if (Now().TimeOfDay < new TimeSpan(6, 30, 0) || Now().TimeOfDay >= TimeSpan.FromMinutes(scheduled ? 541 : 540))
                throw new InvalidOperationException("Outside 06:30–09:00 Chicago window.");
            var list = await Morning(nba, db, store, today, Now().TimeOfDay, root);
            return Print(store.Tick(Now, list, scheduled));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Desk stopped ({ex.GetType().Name}). " +
                (ex is InvalidOperationException or InvalidDataException ? ex.Message : "Check service connectivity and input format."));
            return 1;
        }
    }

    // This morning's shortlist, with a game from an earlier year whatever last night brought.
    public static async Task<Shortlist> Morning(NbaStatsClient nba, AppDbContext db, EditionStore store,
        DateOnly today, TimeSpan time, string root) =>
        await SeasonDesk.LastTimes(db, await LastNight(nba, db, store, today, time, root), root)
            with { OnThisDay = await SeasonDesk.OnThisDay(db, today, root) };

    // From the scoreboard, stored games and season log.
    private static async Task<Shortlist> LastNight(NbaStatsClient nba, AppDbContext db, EditionStore store,
        DateOnly today, TimeSpan time, string root)
    {
        var yesterday = today.AddDays(-1);
        ScoreboardV2Response? board = null;
        FinalScore[] finals;
        string? note;
        try
        {
            board = await Scoreboard(nba, yesterday, time);
            finals = ParseBoard(board, yesterday);
            note = await CalledOff(db, board!);
            // Every listed game was called off, because any other unfinished game stops the parse.
            if (finals.Length == 0 && Listed(board))
                return MorningPaper.AllCalledOff(today, await SeasonDesk.AnyStored(db, yesterday)) with { Note = note };
            if (finals.Length == 0)
                return await SeasonDesk.NoGames(nba, db, yesterday) ? Shortlist.Quiet(today)
                    : throw new InvalidDataException("The scoreboard is empty and nothing confirms a day off. Retry later.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"No confirmed slate ({ex.GetType().Name}).");
            if (await Unsettled(nba, db, board, store.Read(today)?.List, today, time >= EditionStore.LastCall, root) is { } unsettled)
                return unsettled;
            throw;
        }
        var games = await SeasonDesk.Slate(db, yesterday);
        var season = await SeasonDesk.Latest(nba, db, yesterday, finals, root, savedOnly: time.Hours >= 9);
        // The finished games carry the paper, and the note names any that were called off. If a game
        // is called off on the scoreboard but stored as played, the lists differ and Select waits.
        var list = EditionStore.KeepChoice(store.Read(today), MorningPaper.Select(today, finals, games, season),
            [.. (season?.Lesser() ?? [null]).Select(s => MorningPaper.Select(today, finals, games, s))]);
        // Without the season comparison, "nothing met the bar" is only half checked.
        var missing = season == null && list.Stories.Length == 0 && list.Reason == null
            ? "Season highs, slumps and streaks couldn’t be checked for this edition." : null;
        return list with { Note = note != null && missing != null ? $"{note} {missing}" : note ?? missing };
    }

    // The older address answers a day without games with an error, and has kept serving an evening's
    // pregame list for weeks. The newer one is asked whenever the first answer does not settle the night,
    // and replaces it only if it covers the same games and knows at least as much about how they ended.
    private static async Task<ScoreboardV2Response?> Scoreboard(NbaStatsClient nba, DateOnly day, TimeSpan time)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();
        ScoreboardV2Response? older = null;
        try
        {
            older = await nba.GetAsync<ScoreboardV2Response>("scoreboardv2", new()
            {
                ["GameDate"] = day.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
                ["LeagueID"] = "00", ["DayOffset"] = "0"
            });
            ParseBoard(older, day);
            if (Listed(older)) return older;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Trying the newer scoreboard ({ex.GetType().Name}).");
            // The last run has a minute. After a timeout, what an earlier run confirmed is worth more.
            if (time.Hours >= 9 && waited.Elapsed > TimeSpan.FromSeconds(15)) return older;
            // Another date's games say nothing about this night.
            if (older?.Rows("GameHeader")?.Any(row => !row.Text("GAME_DATE_EST").StartsWith($"{day:yyyy-MM-dd}")) == true) older = null;
        }
        try
        {
            var newer = (await nba.GetAsync<ScoreboardV3Response>("scoreboardv3", new()
                { ["GameDate"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["LeagueID"] = "00" }))!.AsV2(day);
            if (!Listed(older)) return newer;
            HashSet<string> Ids(ScoreboardV2Response board) => board.Rows("GameHeader")!.Select(row => row.Text("GAME_ID")).ToHashSet();
            var (known, before) = (Over(newer), Over(older!));
            return Ids(newer).IsSupersetOf(Ids(older!)) && (known > before || known == before && Settled(newer)) ? newer : older;
        }
        catch (Exception) when (older != null) { return older; }

        bool Settled(ScoreboardV2Response board)
        {
            try { ParseBoard(board, day); return true; }
            catch (Exception) { return false; }
        }
        int Over(ScoreboardV2Response board)
        {
            try { return ParseBoard(board, day, finishedOnly: true).Length; }
            catch (Exception) { return 0; }
        }
    }

    // What to save when the night can't be confirmed, or null to leave the saved draft alone and retry.
    // An early draft matters even without stories, because an editor can only hold what exists.
    private static async Task<Shortlist?> Unsettled(NbaStatsClient nba, AppDbContext db, ScoreboardV2Response? board,
        Shortlist? saved, DateOnly today, bool lastCall, string root)
    {
        // A blocked draft from an older release has no public reason to print, so it does not count.
        var kept = saved is { Blocker: not null, Finals: null, Schedule: not EditionSchedule.Unconfirmed } ? null : saved;
        if (await Unfinished(db, board, today) is { } partial)
            return kept is { Blocker: null } && !lastCall ? null : partial;
        if (kept == null) return Shortlist.Unconfirmed(today);
        if (!lastCall) return null;
        // Out of retries. Use what an earlier run confirmed, if it still holds.
        if (kept.Schedule == EditionSchedule.ConfirmedEmpty)
            return Listed(board) || await SeasonDesk.AnyStored(db, today.AddDays(-1)) ? Shortlist.Unconfirmed(today) : kept;
        return kept.Finals == null ? kept : await Recheck(nba, db, kept, today, root);
    }

    // Stored scores can be corrected after a draft is saved. Build the paper again from what is stored
    // now, and use it only if every claim and final in the draft comes out the same.
    private static async Task<Shortlist> Recheck(NbaStatsClient nba, AppDbContext db, Shortlist kept, DateOnly today, string root)
    {
        var games = await SeasonDesk.Slate(db, today.AddDays(-1));
        if (kept.Reason == MorningPaper.NoResults && games.Count > 0) return MorningPaper.AllCalledOff(today, true);
        var slate = games.Select(g => new FinalScore(g.Id, g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore)).ToArray();
        var plain = MorningPaper.Select(today, slate, games);
        var still = kept.Finals!.Intersect(plain.Finals ?? []).ToArray();
        if (still.Length == kept.Finals!.Length)
        {
            // An edition with a reason claims only its finals.
            if (kept.Reason != null) return kept;
            if (still.Length == plain.Finals?.Length)
            {
                var season = await SeasonDesk.Latest(nba, db, today.AddDays(-1), slate, root, savedOnly: true);
                foreach (var now in new[] { season }.Concat(season?.Lesser() ?? []).Select(s => MorningPaper.Select(today, slate, games, s)))
                    if (EditionStore.ClaimsVersion(now) == EditionStore.ClaimsVersion(kept)) return now with { Finals = kept.Finals, Note = kept.Note };
            }
        }
        return MorningPaper.Changed(today, still) with { Note = kept.Note };
    }

    private static bool Listed(ScoreboardV2Response? board) =>
        board?.ResultSets.FirstOrDefault(s => s.Name == "GameHeader")?.RowSet.Count > 0;

    // A sentence for the reader, or null when every listed game went ahead. A game that is also
    // stored as played is left out, because the two sources disagree about it.
    private static async Task<string?> CalledOff(AppDbContext db, ScoreboardV2Response board)
    {
        var games = board.ResultSets.Single(s => s.Name == "GameHeader");
        var off = games.RowSet.Where(row => OffStatus(games, row)).ToArray();
        var ids = off.Select(row => Cell(games, row, "GAME_ID")).ToArray();
        var stored = await db.Games.Where(g => ids.Contains(g.Id)).Select(g => g.Id).ToListAsync();
        off = off.Where(row => !stored.Contains(Cell(games, row, "GAME_ID"))).ToArray();
        if (off.Length == 0) return null;
        var names = await db.Teams.Where(t => t.Name != "").ToDictionaryAsync(t => t.Id, t => t.Name);
        string? Name(List<JsonElement> row, string column) =>
            names.GetValueOrDefault(int.Parse(Cell(games, row, column), CultureInfo.InvariantCulture));
        var pairs = off.Select(row => (Away: Name(row, "VISITOR_TEAM_ID"), Home: Name(row, "HOME_TEAM_ID"))).ToArray();
        var subject = pairs.Any(p => p.Away == null || p.Home == null)
            ? off.Length == 1 ? "One game" : $"{off.Length} games"
            : string.Join(pairs.Length == 2 ? " and " : ", ", pairs.Select(p => $"{p.Away} at {p.Home}"));
        var (verb, isnt) = off.Length == 1 ? ("was", "isn’t") : ("were", "aren’t");
        var how = off.All(row => !Cell(games, row, "GAME_STATUS_TEXT").Trim().StartsWith("Cancel", StringComparison.OrdinalIgnoreCase))
            ? "postponed" : "called off";
        return $"{subject} {verb} {how} and {isnt} part of this edition.";
    }

    // The status text is optional here. Without it, a game that is not final blocks the paper.
    private static bool OffStatus(ScoreboardResultSet games, List<JsonElement> row) =>
        games.Headers.Contains("GAME_STATUS_TEXT") && ScoreboardStatus.CalledOff(Cell(games, row, "GAME_STATUS_TEXT"));

    private static string Cell(ScoreboardResultSet set, List<JsonElement> row, string column)
    {
        var i = set.Headers.IndexOf(column);
        if (i < 0 || i >= row.Count) throw new InvalidDataException($"Missing {column}.");
        return row[i].ToString();
    }

    // The scoreboard lists the night, but a game was never marked final.
    private static async Task<Shortlist?> Unfinished(AppDbContext db, ScoreboardV2Response? board, DateOnly today)
    {
        try
        {
            var finals = ParseBoard(board, today.AddDays(-1), finishedOnly: true);
            var header = board!.ResultSets.Single(s => s.Name == "GameHeader");
            var listed = header.RowSet.Count(row => !OffStatus(header, row));
            if (listed == finals.Length) return null;
            var games = (await SeasonDesk.Slate(db, today.AddDays(-1))).Where(g => finals.Any(f => f.Id == g.Id)).ToArray();
            return MorningPaper.WithoutEveryFinal(today, listed, finals, games) with { Note = await CalledOff(db, board) };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Scoreboard unreadable ({ex.GetType().Name}).");
            return null;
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

    // Every final on the date. A game called off that night is left out. Any other game that is not
    // final stops the parse unless finishedOnly is set.
    public static FinalScore[] ParseBoard(ScoreboardV2Response? board, DateOnly date, bool finishedOnly = false)
    {
        ScoreboardResultSet Set(string name) => board?.ResultSets.SingleOrDefault(s => s.Name == name)
            ?? throw new InvalidDataException($"Missing scoreboard {name}.");
        var games = Set("GameHeader");
        var scores = Set("LineScore");
        return games.RowSet.Where(row => OnDate(row) && !OffStatus(games, row) &&
            (!finishedOnly || Cell(games, row, "GAME_STATUS_ID") == "3")).Select(row =>
        {
            try { return Final(row); }
            // A finished game without a readable score counts as one without a final.
            catch (Exception) when (finishedOnly) { return null; }
        }).OfType<FinalScore>().ToArray();

        FinalScore Final(List<JsonElement> row)
        {
            string Field(string name) => Cell(games, row, name);
            if (Field("GAME_STATUS_ID") != "3") throw new InvalidDataException("Scoreboard has unfinished games. Retry later.");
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
        }

        bool OnDate(List<JsonElement> row) =>
            Cell(games, row, "GAME_DATE_EST").Split('T')[0] == date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                ? true : throw new InvalidDataException("Scoreboard has wrong-date games. Retry later.");
    }
}
