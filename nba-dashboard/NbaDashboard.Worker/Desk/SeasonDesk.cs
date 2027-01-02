using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NbaDashboard.Core;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Worker.Desk;

// Gathers what SeasonStories needs. Reads the database and the provider's season player log.
public static class SeasonDesk
{
    private static int SeasonOf(DateOnly day) => day.Month >= 10 ? day.Year : day.Year - 1;

    // This morning's ranking. A failure returns null and the single-game rules carry the paper.
    // The log is kept in the private desk folder, so a later timeout cannot change the draft
    // under an editor's choice. Stored box scores are checked against it every time.
    // savedOnly skips the second look at a disputed log, for a run that must match the draft or has a minute left.
    public static async Task<SeasonPicks?> Latest(NbaStatsClient nba, AppDbContext db, DateOnly day,
        IReadOnlyList<FinalScore> slate, string root, bool savedOnly = false)
    {
        try
        {
            var kept = SeasonFile(root, day);
            if (!File.Exists(kept))
            {
                var first = await Fresh();
                await Keep(kept, first);
                return await Picks(db, day, first, root);
            }
            var picks = await Picks(db, day, JsonSerializer.Deserialize<PlayerLine[]>(await File.ReadAllTextAsync(kept))!, root);
            if (savedOnly || Disputes(picks) == 0) return picks;
            // A box score corrected since the log was saved looks like a dispute. Ask whether the log has caught up.
            try
            {
                var log = await Fresh();
                var later = await Picks(db, day, log, root);
                if (Disputes(later) >= Disputes(picks)) return picks;
                await Keep(kept, log);
                return later;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Keeping the saved season log ({ex.GetType().Name}).");
                return picks;
            }
        }
        catch (Exception ex)
        {
            // Never let this optional layer stop the morning paper.
            Console.Error.WriteLine($"Season stories skipped ({ex.GetType().Name}).");
            return null;
        }

        int Disputes(SeasonPicks picks) =>
            slate.Sum(g => (picks.Disputed.Contains((g.Id, g.HomeId)) ? 1 : 0) + (picks.Disputed.Contains((g.Id, g.AwayId)) ? 1 : 0));

        async Task<IReadOnlyList<PlayerLine>> Fresh()
        {
            var log = await Log(nba, day);
            if (!Covers(log, day, slate)) throw new InvalidDataException("Last night is incomplete in the season log.");
            Directory.CreateDirectory(root);
            return log;
        }
    }

    private static async Task<SeasonPicks> Picks(AppDbContext db, DateOnly day, IReadOnlyList<PlayerLine> log, string root)
    {
        var stored = await Stored(db, day);
        return SeasonPicks.From([.. await TryCareerHighs(db, day, log, root), .. SeasonStories.Find(day, log, stored)])
            with { Disputed = SeasonStories.Disputed(day, log, stored), Facts = await TryFacts(db, day, log, stored, root) };
    }

    // Everything the other kinds of story are checked against. Without it the scoring stories still run.
    private static async Task<NightFacts?> TryFacts(AppDbContext db, DateOnly day, IReadOnlyList<PlayerLine> log, IReadOnlyList<Game> stored, string root)
    {
        try { return NightFacts.From(day, log, stored, await TryPast(db, day, root)); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Wider story search skipped ({ex.GetType().Name}).");
            return null;
        }
    }

    // Tried twice, because losing it between two runs would take a story from a draft an editor has seen.
    private static async Task<PlayerLine[]> TryPast(AppDbContext db, DateOnly day, string root)
    {
        for (var attempt = 1; ; attempt++)
            try { return await PastSeasons(db, day, root); }
            catch (Exception ex)
            {
                if (attempt < 2) continue;
                Console.Error.WriteLine($"Earlier seasons skipped ({ex.GetType().Name}).");
                return [];
            }
    }

    // How far back a losing run against one team, or a return to an old team, is looked up.
    private const int SeasonsBack = 8;

    // Finished seasons whose games and scores are the same in the database and the kept log, newest
    // first. Stops at the first that is missing or differs, because a run cannot be followed past a gap.
    private static async Task<PlayerLine[]> PastSeasons(AppDbContext db, DateOnly day, string root)
    {
        var past = new List<PlayerLine>();
        for (var year = SeasonOf(day) - 1; year >= Math.Max(FirstSeason, SeasonOf(day) - SeasonsBack) && File.Exists(PastFile(root, year)); year--)
        {
            var log = await Past(root, year);
            var prefix = IdPrefix(year);
            var games = await db.Games.Where(g => g.Id.StartsWith(prefix) && !g.Postseason)
                .Select(g => new { g.Id, g.Date, g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore }).ToListAsync();
            var scores = games.SelectMany(g => new TeamNight[]
            {
                new(g.Id, DateOnly.FromDateTime(g.Date), g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore),
                new(g.Id, DateOnly.FromDateTime(g.Date), g.VisitorTeamId, g.VisitorScore, g.HomeTeamId, g.HomeScore)
            });
            if (!NightFacts.Results(log).ToHashSet().SetEquals(scores)) break;
            past.AddRange(log);
        }
        return [.. past];
    }

    // Without the career check the same nights are still told as season highs.
    private static async Task<IReadOnlyList<SeasonStory>> TryCareerHighs(AppDbContext db, DateOnly day, IReadOnlyList<PlayerLine> log, string root)
    {
        try { return await CareerHighs(db, day, log, root); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Career highs skipped ({ex.GetType().Name}).");
            return [];
        }
    }

    // The database starts here. Anyone who played in this season may have earlier games it lacks.
    private const int FirstSeason = 1996;

    // Which of tonight's scorers set a career high. Nobody, until every earlier season's log is on disk.
    private static async Task<IReadOnlyList<SeasonStory>> CareerHighs(AppDbContext db, DateOnly day, IReadOnlyList<PlayerLine> log, string root)
    {
        var years = Enumerable.Range(FirstSeason, SeasonOf(day) - FirstSeason).ToArray();
        if (!years.All(year => File.Exists(PastFile(root, year)))) return [];
        var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var tonight = log.Where(l => l.Date == day && l.Points >= 20).ToDictionary(l => l.PlayerId, l => l.Points);
        var scorers = tonight.Keys.ToArray();
        var before = await db.PlayerGameStats
            .Where(p => scorers.Contains(p.PlayerId) && p.Minutes > 0 && p.Game.Date < midnight && !p.Game.Postseason && p.GameId.StartsWith("002"))
            .GroupBy(p => p.PlayerId).Select(g => new { Player = g.Key, Games = g.Count(), High = g.Max(p => p.Points) }).ToListAsync();
        var players = before.Where(b => b.Games >= SeasonStories.CareerGames && b.High < tonight[b.Player]).Select(b => b.Player).ToArray();
        if (players.Length == 0) return [];

        // Every line of every game these players were in. Both teams' lines together prove its score.
        var careers = players.ToDictionary(p => p, _ => new List<PlayerLine>(log));
        foreach (var year in years)
        {
            var games = (await Past(root, year)).ToLookup(l => l.GameId);
            foreach (var game in games)
                foreach (var player in players)
                    if (game.Any(l => l.PlayerId == player)) careers[player].AddRange(game);
        }
        var stories = new List<SeasonStory>();
        foreach (var (player, lines) in careers)
        {
            if (lines.Any(l => l.PlayerId == player && l.GameId.StartsWith(IdPrefix(FirstSeason), StringComparison.Ordinal))) continue;
            var stored = await db.Games.AsNoTracking()
                .Where(g => g.Date <= midnight && !g.Postseason && g.Id.StartsWith("002") && g.PlayerGameStats.Any(p => p.PlayerId == player))
                .Include(g => g.HomeTeam).Include(g => g.VisitorTeam)
                .Include(g => g.PlayerGameStats.Where(p => p.PlayerId == player)).AsSplitQuery().ToListAsync();
            stored.ForEach(NameTeams);
            if (SeasonStories.CareerHigh(day, player, lines, stored) is { } high) stories.Add(high);
        }
        return stories;
    }

    // The biggest scoring game stored for this month and day in an earlier year, if that season's log
    // proves it. Never called the best ever, because the archive can have gaps.
    public static async Task<Story?> OnThisDay(AppDbContext db, DateOnly edition, string root)
    {
        try
        {
            var dates = Enumerable.Range(FirstSeason, Math.Max(0, edition.Year - FirstSeason))
                .Where(year => edition.Day <= DateTime.DaysInMonth(year, edition.Month))
                .Select(year => new DateTime(year, edition.Month, edition.Day, 0, 0, 0, DateTimeKind.Utc)).ToArray();
            var biggest = await db.PlayerGameStats
                .Where(p => dates.Contains(p.Game.Date) && p.Points >= 40 && p.Game.Status == "Final" && !p.Game.Postseason && p.GameId.StartsWith("002"))
                .OrderByDescending(p => p.Points).ThenByDescending(p => p.Game.Date).ThenBy(p => p.PlayerId)
                .Select(p => new { p.GameId, p.PlayerId, p.Game.Date }).Take(10).ToListAsync();
            foreach (var pick in biggest)
            {
                var day = DateOnly.FromDateTime(pick.Date);
                if (!File.Exists(PastFile(root, SeasonOf(day)))) continue;
                var game = (await Slate(db, day)).Single(g => g.Id == pick.GameId);
                NameTeams(game);
                var player = game.PlayerGameStats.Single(p => p.PlayerId == pick.PlayerId);
                if (StoryArticle.Name(player).Length > 0 && game.HomeTeam.Abbreviation != "" && game.VisitorTeam.Abbreviation != "" &&
                    SeasonStories.Proven(game, await Past(root, SeasonOf(day))) &&
                    // Without a proven length there is no result to print, and the page needs its date.
                    MorningPaper.OnThisDay(game, player) is { Article.Game: not null } story)
                    return story;
            }
        }
        catch (Exception ex)
        {
            // An extra that never costs the morning its paper.
            Console.Error.WriteLine($"This day in history skipped ({ex.GetType().Name}).");
        }
        return null;
    }

    // Adds the most recent earlier game like it under each big scoring game. A failure leaves the
    // paper as it was. A wrong "first since" is worse than none, so any gap or disagreement drops it.
    public static async Task<Shortlist> LastTimes(AppDbContext db, Shortlist list, string root, IReadOnlyList<PlayerLine>? season = null)
    {
        var day = list.Edition.AddDays(-1);
        var plain = list with { Stories = [.. list.Stories.Select(Without)], Teams = list.Teams?.Select(Without).ToArray() };
        try
        {
            if ((plain.Stories.Length == 0 && plain.Teams is null or []) || (season == null && !File.Exists(SeasonFile(root, day)))) return plain;
            season ??= JsonSerializer.Deserialize<PlayerLine[]>(await File.ReadAllTextAsync(SeasonFile(root, day)))!;
            var logs = new Dictionary<int, PlayerLine[]> { [SeasonOf(day)] = season.Where(l => l.Date <= day).ToArray() };
            // A team's story is often the paper's own, so each performance is looked up once.
            var told = new Dictionary<(string, int), string?>();
            async Task<Story[]> Tell(Story[] stories)
            {
                var done = new List<Story>();
                foreach (var story in stories)
                {
                    if (story is not { PlayerId: { } player, Angle: not "slump" }) { done.Add(story); continue; }
                    if (!told.TryGetValue((story.GameId, player), out var line))
                        told[(story.GameId, player)] = line = await LastTimeLike(db, day, story.GameId, player, logs, root);
                    done.Add(story with { LastTime = line });
                }
                return [.. done];
            }
            return plain with { Stories = await Tell(plain.Stories), Teams = plain.Teams is { } teams ? await Tell(teams) : null };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Last time skipped ({ex.GetType().Name}).");
            return plain;
        }

        static Story Without(Story story) => story with { LastTime = null };
    }

    // Walks back one season at a time from the night in question and stops at the first night anyone matched it.
    private static async Task<string?> LastTimeLike(AppDbContext db, DateOnly day, string gameId, int player, Dictionary<int, PlayerLine[]> logs, string root)
    {
        if (logs[SeasonOf(day)].SingleOrDefault(l => l.GameId == gameId && l.PlayerId == player) is not { } featured ||
            Milestone.Of(featured) is not { } milestone) return null;
        bool Counts(PlayerLine l) => (!milestone.OneTeam || l.TeamId == featured.TeamId) && milestone.ReachedBy(l);
        var tonight = logs[SeasonOf(day)].Count(l => l.Date == day && Counts(l));
        PlayerLine[] last = [];
        for (var year = SeasonOf(day); year >= FirstSeason && last.Length == 0; year--)
        {
            if (!logs.TryGetValue(year, out var log))
            {
                if (!File.Exists(PastFile(root, year))) return null;
                logs[year] = log = await Past(root, year);
            }
            var before = log.Where(l => l.Date < day && Counts(l)).ToArray();
            if (before.Length > 0) last = before.Where(l => l.Date == before.Max(b => b.Date)).ToArray();
            var from = last.Length > 0 ? last[0].Date : DateOnly.MinValue;
            var span = log.Where(l => l.Date >= from).ToArray();
            if (span.Length == 0 || span.Any(milestone.Unknown) || !await Agrees(db, year, from, day, span, milestone)) return null;
        }
        var ids = last.Select(l => l.GameId).Append(gameId).ToArray();
        var games = await db.Games.AsNoTracking().Where(g => ids.Contains(g.Id)).Include(g => g.HomeTeam).Include(g => g.VisitorTeam)
            .Include(g => g.PlayerGameStats).ThenInclude(p => p.Player).AsSplitQuery().ToDictionaryAsync(g => g.Id);
        foreach (var game in games.Values) NameTeams(game);
        return LastTime.Tell(milestone, featured, tonight, games[gameId], last.Select(l => (l, games[l.GameId])).ToArray());
    }

    // Whether the database holds exactly the games in this part of a season's log, and the same big nights in them.
    private static async Task<bool> Agrees(AppDbContext db, int year, DateOnly from, DateOnly through, PlayerLine[] log, Milestone milestone)
    {
        var (start, end) = (from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), through.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var prefix = IdPrefix(year);
        var games = await db.Games.Where(g => g.Id.StartsWith(prefix) && g.Date >= start && g.Date <= end)
            .Select(g => new { g.Id, g.Date, Whole = g.Status == "Final" && !g.Postseason }).ToListAsync();
        if (games.Any(g => !g.Whole) || !games.Select(g => (g.Id, DateOnly.FromDateTime(g.Date))).ToHashSet().SetEquals(log.Select(l => (l.GameId, l.Date)))) return false;
        var big = await db.PlayerGameStats.Where(p => p.GameId.StartsWith(prefix) && p.Game.Date >= start && p.Game.Date <= end &&
                p.Points >= milestone.Points && p.Rebounds >= milestone.Rebounds && p.Assists >= milestone.Assists)
            .Select(p => new { p.GameId, p.TeamId, p.PlayerId, p.Points, p.Rebounds, p.Assists }).ToListAsync();
        // Rebounds and assists count only when the sentence will print them.
        return big.Select(p => (p.GameId, p.TeamId, p.PlayerId, p.Points, milestone.PointsOnly ? 0 : p.Rebounds, milestone.PointsOnly ? 0 : p.Assists)).Order()
            .SequenceEqual(log.Where(milestone.ReachedBy).Select(l => (l.GameId, l.TeamId, l.PlayerId, l.Points, milestone.PointsOnly ? 0 : l.Rebounds!.Value, milestone.PointsOnly ? 0 : l.Assists!.Value)).Order());
    }

    private static void NameTeams(Game game)
    {
        var season = SeasonOf(DateOnly.FromDateTime(game.Date));
        (game.HomeTeam, game.VisitorTeam) = (Franchise.In(season, game.HomeTeam), Franchise.In(season, game.VisitorTeam));
    }

    private static string SeasonFile(string root, DateOnly day) => Path.Combine(root, $"season-{day:yyyy-MM-dd}.json");
    private static string PastFile(string root, int year) => Path.Combine(root, $"log-{year}.json");
    private static string IdPrefix(int year) => $"002{year % 100:D2}";
    private static async Task<PlayerLine[]> Past(string root, int year) =>
        JsonSerializer.Deserialize<PlayerLine[]>(await File.ReadAllTextAsync(PastFile(root, year)))!;

    // Downloads each finished season's log once, newest first, and keeps it. Call it
    // only before the day's first draft. Stops at the first failure, and the next morning carries on.
    public static async Task<int> KeepPastLogs(NbaStatsClient nba, DateOnly today, string root)
    {
        Directory.CreateDirectory(root);
        var missing = Enumerable.Range(FirstSeason, SeasonOf(today) - FirstSeason).Reverse().Where(year => !HasRebounds(PastFile(root, year))).ToArray();
        for (var i = 0; i < missing.Length; i++)
        {
            try
            {
                var log = Lines(await Request(nba, missing[i]));
                // The shortest season since 1996 had about 725 games.
                if (log.Any(l => !l.GameId.StartsWith(IdPrefix(missing[i]), StringComparison.Ordinal)) || log.DistinctBy(l => l.GameId).Count() < 700)
                    throw new InvalidDataException("Incomplete season log.");
                await Keep(PastFile(root, missing[i]), log);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Season {missing[i]} log not saved ({ex.GetType().Name}).");
                return missing.Length - i;
            }
        }
        return 0;
    }

    // A log kept by an earlier release has points only. It stays in use until its replacement arrives.
    private static bool HasRebounds(string file)
    {
        if (!File.Exists(file) || new FileInfo(file).Length == 0) return false;
        using var reader = new StreamReader(file);
        // A file cut short is fetched again.
        reader.BaseStream.Seek(-1, SeekOrigin.End);
        if (reader.BaseStream.ReadByte() != ']') return false;
        reader.BaseStream.Seek(0, SeekOrigin.Begin);
        var start = new char[400];
        return new string(start, 0, reader.ReadBlock(start)).Contains($"\"{nameof(PlayerLine.Rebounds)}\":", StringComparison.Ordinal);
    }

    private static async Task Keep(string file, IReadOnlyList<PlayerLine> log)
    {
        await using (var tmp = File.Create(file + ".tmp"))
        {
            await JsonSerializer.SerializeAsync(tmp, log);
            tmp.Flush(flushToDisk: true);
        }
        File.Move(file + ".tmp", file, true);
    }

    private static bool Covers(IReadOnlyList<PlayerLine> log, DateOnly day, IReadOnlyList<FinalScore> slate) =>
        log.Where(l => l.Date == day).GroupBy(l => (l.GameId, l.TeamId)).Select(g => (g.Key.GameId, g.Key.TeamId, g.Sum(l => l.Points)))
            .ToHashSet().SetEquals(slate.SelectMany(s => new[] { (s.Id, s.HomeId, s.Home), (s.Id, s.AwayId, s.Away) }));

    // An empty scoreboard alone never proves a quiet day. The league's season schedule, which also
    // lists playoffs, must have games but none on this date, and no game may be stored for it.
    // The season player log cannot stand in: it is regular season only and can lag a night behind.
    public static async Task<bool> NoGames(NbaStatsClient nba, AppDbContext db, DateOnly day)
    {
        try
        {
            if (await AnyStored(db, day)) return false;
            var season = SeasonName(day);
            var schedule = (await nba.GetAsync<ScheduleLeagueV2Response>("scheduleleaguev2", new()
                { ["LeagueID"] = "00", ["Season"] = season }))?.LeagueSchedule;
            if (schedule?.SeasonYear != season) return false;
            var dates = schedule.GameDates.Where(d => d.Games.Count > 0)
                .Select(d => (Day: DateOnly.ParseExact(d.GameDate.Split(' ')[0], "MM/dd/yyyy", CultureInfo.InvariantCulture), d.Games))
                .OrderBy(d => d.Day).ToArray();
            // The list must reach past this date on both sides. After the season it can only end early,
            // so its last game must be from the Finals: "004", two season digits, "00", then round 4.
            return dates.Length > 0 && dates[0].Day < day && dates.All(d => d.Day != day) &&
                (dates[^1].Day > day || dates[^1].Games.All(g => g.GameId.Length == 10 && g.GameId.StartsWith("004", StringComparison.Ordinal) && g.GameId[7] == '4'));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Quiet day not confirmed ({ex.GetType().Name}).");
            return false;
        }
    }

    public static Task<bool> AnyStored(AppDbContext db, DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return db.Games.AnyAsync(g => g.Date == midnight);
    }

    private static string SeasonName(DateOnly day) => NbaCalendar.SeasonLabel(SeasonOf(day));

    // The current team names are right back to this season. Earlier ones would print a renamed team.
    private const int FirstNamedSeason = 2015;

    // A labeled reconstruction from a stored season, checked against the same log. The caller says
    // whether the rows are real, because made-up rows look the same from here.
    public static async Task<PublishedEdition> Replay(AppDbContext db, IReadOnlyList<PlayerLine> log, DateOnly edition, string source, string root)
    {
        var day = edition.AddDays(-1);
        if (SeasonOf(day) < FirstNamedSeason)
            throw new InvalidDataException($"Team names before {FirstNamedSeason}-{(FirstNamedSeason + 1) % 100} are not stored.");
        var slate = await Slate(db, day);
        var tonight = log.Where(l => l.Date == day).ToLookup(l => l.GameId);
        // Every game in the log must be stored, and MorningPaper compares each score.
        if (!tonight.Select(g => g.Key).Order(StringComparer.Ordinal)
                .SequenceEqual(slate.Select(g => g.Id).Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Stored games differ from the season log.");
        int Points(string game, int team) => tonight[game].Where(l => l.TeamId == team).Sum(l => l.Points);
        var scores = slate.Select(g => new FinalScore(g.Id, g.HomeTeamId, Points(g.Id, g.HomeTeamId),
            g.VisitorTeamId, Points(g.Id, g.VisitorTeamId))).ToArray();
        var list = await LastTimes(db, MorningPaper.Select(edition, scores, slate, await Picks(db, day, log, root)), root, log) with { OnThisDay = await OnThisDay(db, edition, root) };
        // A finished season has nothing left to wait for, so a gap is an error and not a limited edition.
        if (list.Reason != null) throw new InvalidDataException(list.Blocker);
        var issue = new Edition(list, EditionStore.VersionOf(list), "auto", "reconstructed");
        return EditionStore.Public(issue, source, reconstructed: true);
    }

    public static async Task<IReadOnlyList<PlayerLine>> Log(NbaStatsClient nba, DateOnly through) =>
        Parse(await Request(nba, SeasonOf(through)), through);

    // This endpoint answers in the same table format as the game finder.
    private static Task<LeagueGameFinderResponse?> Request(NbaStatsClient nba, int year) =>
        nba.GetAsync<LeagueGameFinderResponse>("leaguegamelog", new()
        {
            ["Counter"] = "0", ["Direction"] = "ASC", ["LeagueID"] = "00", ["PlayerOrTeam"] = "P",
            ["Season"] = NbaCalendar.SeasonLabel(year), ["SeasonType"] = "Regular Season", ["Sorter"] = "DATE"
        });

    public static IReadOnlyList<PlayerLine> Parse(LeagueGameFinderResponse? response, DateOnly through)
    {
        var log = Lines(response, detail: true).Where(l => l.Date <= through).ToArray();
        // A log without last night is not ready yet. Do not keep it.
        return log.Any(l => l.Date == through) ? log : throw new InvalidDataException($"The season log has no games on {through}.");
    }

    // Detail triples the size of a kept log, and only the current season needs it.
    private static List<PlayerLine> Lines(LeagueGameFinderResponse? response, bool detail = false)
    {
        var set = response?.ResultSets.FirstOrDefault() ?? throw new InvalidDataException("Missing season log.");
        int Column(string name) => set.Headers.IndexOf(name) is >= 0 and var i ? i
            : throw new InvalidDataException($"Missing {name}.");
        var (game, date, team, player, pts) =
            (Column("GAME_ID"), Column("GAME_DATE"), Column("TEAM_ID"), Column("PLAYER_ID"), Column("PTS"));
        // Stories about more than points need these, and are left out without them.
        var (reb, ast) = (set.Headers.IndexOf("REB"), set.Headers.IndexOf("AST"));
        var rest = new[] { "STL", "BLK", "FGM", "FGA", "FG3M", "FTM", "PLUS_MINUS" }.Select(name => set.Headers.IndexOf(name)).ToArray();
        int? Extra(List<JsonElement> row, int at) => at >= 0 && at < row.Count && row[at].ValueKind == JsonValueKind.Number && row[at].TryGetInt32(out var n) ? n : null;
        BoxDetail? Detail(List<JsonElement> row) => detail && rest.Select(at => Extra(row, at)).ToArray() is
            [{ } steals, { } blocks, { } made, { } attempts, { } threes, { } free, { } margin] ? new(steals, blocks, made, attempts, threes, free, margin) : null;
        var log = new List<PlayerLine>();
        foreach (var row in set.RowSet)
        {
            var day = DateOnly.ParseExact(row[date].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var id = row[game].GetString()!;
            if (!id.StartsWith("002", StringComparison.Ordinal)) continue;
            if (row[pts].ValueKind != JsonValueKind.Number) throw new InvalidDataException($"Missing points in {id}.");
            log.Add(new(id, day, row[team].GetInt32(), row[player].GetInt32(), row[pts].GetInt32(), Extra(row, reb), Extra(row, ast), Detail(row)));
        }
        return log;
    }

    private static async Task<IReadOnlyList<Game>> Stored(AppDbContext db, DateOnly day)
    {
        var year = SeasonOf(day);
        return await db.Games.AsNoTracking()
            .Where(g => g.Season.Year == year && !g.Postseason && g.Id.StartsWith("002"))
            .Include(g => g.HomeTeam).Include(g => g.VisitorTeam)
            .Include(g => g.PlayerGameStats).AsSplitQuery().ToListAsync();
    }

    public static Task<List<Game>> Slate(AppDbContext db, DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        return db.Games.AsNoTracking().Where(g => g.Date == midnight)
            .Include(g => g.HomeTeam).Include(g => g.VisitorTeam)
            .Include(g => g.PlayerGameStats).ThenInclude(p => p.Player)
            .Include(g => g.PlayerGameAdvanced).AsSplitQuery().ToListAsync();
    }
}
