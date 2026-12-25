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
    public static async Task<SeasonPicks?> Latest(NbaStatsClient nba, AppDbContext db, DateOnly day,
        IReadOnlyList<FinalScore> slate, string root)
    {
        try
        {
            var kept = Path.Combine(root, $"season-{day:yyyy-MM-dd}.json");
            IReadOnlyList<PlayerLine> log;
            if (File.Exists(kept))
                log = JsonSerializer.Deserialize<PlayerLine[]>(await File.ReadAllTextAsync(kept))!;
            else
            {
                log = await Log(nba, day);
                if (!Covers(log, day, slate)) throw new InvalidDataException("Last night is incomplete in the season log.");
                Directory.CreateDirectory(root);
                await File.WriteAllTextAsync(kept + ".tmp", JsonSerializer.Serialize(log));
                File.Move(kept + ".tmp", kept, true);
            }
            return SeasonStories.Select(day, log, await Stored(db, day));
        }
        catch (Exception ex)
        {
            // Never let this optional layer stop the morning paper.
            Console.Error.WriteLine($"Season stories skipped ({ex.GetType().Name}).");
            return null;
        }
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
    public static async Task<PublishedEdition> Replay(AppDbContext db, IReadOnlyList<PlayerLine> log, DateOnly edition, string source)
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
        var list = MorningPaper.Select(edition, scores, slate, SeasonStories.Select(day, log, await Stored(db, day)));
        // A finished season has nothing left to wait for, so a gap is an error and not a limited edition.
        if (list.Reason != null) throw new InvalidDataException(list.Blocker);
        var issue = new Edition(list, EditionStore.VersionOf(list), "auto", "reconstructed");
        return EditionStore.Public(issue, source, reconstructed: true);
    }

    public static async Task<IReadOnlyList<PlayerLine>> Log(NbaStatsClient nba, DateOnly through) =>
        // This endpoint answers in the same table format as the game finder.
        Parse(await nba.GetAsync<LeagueGameFinderResponse>("leaguegamelog", new()
        {
            ["Counter"] = "0", ["Direction"] = "ASC", ["LeagueID"] = "00", ["PlayerOrTeam"] = "P",
            ["Season"] = SeasonName(through), ["SeasonType"] = "Regular Season", ["Sorter"] = "DATE"
        }), through);

    public static IReadOnlyList<PlayerLine> Parse(LeagueGameFinderResponse? response, DateOnly through)
    {
        var set = response?.ResultSets.FirstOrDefault() ?? throw new InvalidDataException("Missing season log.");
        int Column(string name) => set.Headers.IndexOf(name) is >= 0 and var i ? i
            : throw new InvalidDataException($"Missing {name}.");
        var (game, date, team, player, pts) =
            (Column("GAME_ID"), Column("GAME_DATE"), Column("TEAM_ID"), Column("PLAYER_ID"), Column("PTS"));
        var log = new List<PlayerLine>();
        foreach (var row in set.RowSet)
        {
            var day = DateOnly.ParseExact(row[date].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var id = row[game].GetString()!;
            if (day > through || !id.StartsWith("002", StringComparison.Ordinal)) continue;
            if (row[pts].ValueKind != JsonValueKind.Number) throw new InvalidDataException($"Missing points in {id}.");
            log.Add(new(id, day, row[team].GetInt32(), row[player].GetInt32(), row[pts].GetInt32()));
        }
        // A log without last night is not ready yet. Do not keep it.
        return log.Any(l => l.Date == through) ? log : throw new InvalidDataException($"The season log has no games on {through}.");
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
