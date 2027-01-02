using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

// Career highs and this day in history, which both lean on the logs of finished seasons.
public class PastSeasonsTests : IAsyncLifetime
{
    private const int Star = 7, Elder = 201, Sonics = 1610612760, Rival = 1610612738;
    private static readonly DateOnly Night = new(2023, 12, 9);
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
    private readonly Dictionary<int, List<PlayerLine>> logs = Enumerable.Range(1996, 28).ToDictionary(y => y, _ => new List<PlayerLine>());
    private readonly Dictionary<int, Season> seasons = [];

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        db.Teams.Add(new() { Id = Sonics, City = "Oklahoma City", Name = "Thunder", Abbreviation = "OKC", Conference = "", Division = "" });
        db.Teams.Add(new() { Id = Rival, City = "Boston", Name = "Celtics", Abbreviation = "BOS", Conference = "", Division = "" });
        db.Players.Add(new() { Id = Star, FirstName = "Sam", LastName = "Rivers", TeamId = Sonics });
        foreach (var id in Enumerable.Range(100, 8)) db.Players.Add(new() { Id = id, FirstName = "Sample", LastName = $"{id}", TeamId = id < 104 ? Sonics : Rival });
        db.Players.Add(new() { Id = Elder, FirstName = "Lou", LastName = "Marsh", TeamId = Sonics });
        db.Players.Add(new() { Id = 200, FirstName = "Sample", LastName = "200", TeamId = Rival });
        // 45 games in each of two seasons, then six this season and tonight. The best is 28 in January 2022.
        foreach (var year in new[] { 2021, 2022 })
            for (var i = 0; i < 45; i++) Add(new DateOnly(year, 12, 1).AddDays(i), year == 2021 && i == 40 ? 28 : 8 + i % 5);
        for (var i = 0; i < 6; i++) Add(Night.AddDays(i - 6), 10 + i);
        await Save();
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        dir.Delete(true);
    }

    private Game Add(DateOnly day, int points, int scorer = Star, int rival = 19)
    {
        var year = day.Month >= 10 ? day.Year : day.Year - 1;
        var season = seasons.TryGetValue(year, out var known) ? known : seasons[year] = new() { Year = year };
        var game = new Game { Id = $"002{year % 100:D2}{logs[year].DistinctBy(l => l.GameId).Count() + 1:D5}", Season = season.Id > 0 ? null! : season, SeasonId = season.Id, Status = "Final",
            Date = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), HomeTeamId = Sonics, VisitorTeamId = Rival };
        void Row(int player, int team, int pts) => game.PlayerGameStats.Add(new() { GameId = game.Id, PlayerId = player, TeamId = team, Minutes = 48, Points = pts });
        Row(scorer, Sonics, points);
        for (var i = 100; i < 104; i++) Row(i, Sonics, 19);
        for (var i = 104; i < 108; i++) Row(i, Rival, i == 104 ? rival : 19);
        // A fifth starter for the visitors, who never takes a shot.
        Row(200, Rival, 0);
        (game.HomeScore, game.VisitorScore) = (points + 76, 57 + rival);
        foreach (var p in game.PlayerGameStats) game.PlayerGameAdvanced.Add(new() { GameId = game.Id, PlayerId = p.PlayerId, TeamId = p.TeamId });
        db.Games.Add(game);
        logs[year].AddRange(game.PlayerGameStats.Select(p => new PlayerLine(game.Id, day, p.TeamId, p.PlayerId, p.Points)));
        return game;
    }

    private async Task Save()
    {
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        foreach (var (year, log) in logs.Where(l => l.Key < 2023))
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"log-{year}.json"), JsonSerializer.Serialize(log));
    }

    private async Task<PublishedEdition> Paper(int tonight)
    {
        Add(Night, tonight);
        await Save();
        return await SeasonDesk.Replay(db, logs[2023], Night.AddDays(1), EditionSource.Fictional, dir.FullName);
    }
    private async Task<PublishedStory> Lead(int tonight) => (await Paper(tonight)).Stories[0];

    [Fact]
    public async Task ACareerHighLeadsWithTheOldHighAndEveryGameBehindIt()
    {
        Add(new(2001, 12, 10), 61, Elder);
        Add(new(2019, 2, 3), 52, Elder);
        // A season without a single game would be a gap, so the last time could not be proven.
        foreach (var year in new[] { 2019, 2020 }) Add(new(year, 12, 2), 11, Elder);
        var paper = await Paper(54);
        if (Environment.GetEnvironmentVariable("PAST_SEASONS_OUTPUT") is { Length: > 0 } path)
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(paper, EditionStore.Json));
        Assert.Equal("Lou Marsh scored 61 on this day in 2001", paper.OnThisDay!.Headline);
        // The same team played last night, and that still does not relate the two.
        Assert.Empty(paper.OnThisDay.Related);
        var story = paper.Stories[0];
        Assert.Equal("Sam Rivers nearly doubled his regular-season career high, from 28 to 54", story.Headline);
        Assert.Contains("The previous high was 28 points, first reached on January 10, 2022, in 96 regular-season games.", story.Deck);
        Assert.EndsWith("-career-high-7", story.Id);
        Assert.Equal("This was the first regular-season 50-point game since February 3, 2019, when Lou Marsh had 52 points for Oklahoma City against Boston.", story.LastTime);
        Assert.Null(paper.OnThisDay.LastTime);
        Assert.Equal(("breakout", 97, 54), (story.Art!.Graphic, story.Art.Scores.Length, story.Art.Scores[^1]));
        Assert.Equal(new object[] { "Dec 9, 2023", "BOS", 54, "W 130–76" }, story.Evidence!.Rows[0]);
        Assert.Equal(new object[] { "Jan 10, 2022", "BOS", 28, "W 104–76" }, story.Evidence.Rows[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALosingRunAgainstOneTeamIsFollowedOnlyThroughSeasonsThatAgree(bool gap)
    {
        Add(new(2021, 11, 20), 9, rival: 40);
        var middle = Add(new(2022, 11, 20), 9);
        Add(Night, 12, rival: 60);
        if (gap) middle.VisitorScore = 75;
        await Save();
        var paper = await SeasonDesk.Replay(db, logs[2023], Night.AddDays(1), EditionSource.Fictional, dir.FullName);
        var story = paper.Stories.Concat(paper.ReadingRoom).SingleOrDefault(s => s.Id.Contains("-jinx-"));
        Assert.Equal(gap ? null : "Boston beat Oklahoma City after 97 straight regular-season losses to them", story?.Headline);
        if (gap) return;
        Assert.Equal(new StoryFigure("97", "Straight losses to them"), story!.Figure);
        Assert.Contains("was on November 20, 2021.", story.Deck);
    }

    [Fact]
    public async Task ATeamsReportNamesTheLastTimeOnlyForABigGame()
    {
        Add(new(2023, 11, 20), 9, Elder, rival: 45);
        Add(Night, 40, rival: 44);
        await Save();
        var paper = await SeasonDesk.Replay(db, logs[2023], Night.AddDays(1), EditionSource.Fictional, dir.FullName);
        if (Environment.GetEnvironmentVariable("TEAM_LAST_OUTPUT") is { Length: > 0 } path)
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(paper, EditionStore.Json));
        var report = Assert.Single(paper.TeamStories!);
        Assert.Equal("Sample 104 led Boston with 44 in a loss to Oklahoma City", report.Headline);
        Assert.Equal("This was the first regular-season 40-point game for Boston since his own 45 points against Oklahoma City on November 20, 2023.", report.LastTime);
        // The lead has a big game too, but no earlier one for its team is on file.
        Assert.Equal(40, paper.Stories[0].Split![0].Value);
        Assert.Null(paper.Stories[0].LastTime);
    }

    [Fact]
    public async Task ASmallerStepIsStillACareerHigh() =>
        Assert.Equal("Sam Rivers scored 40, a regular-season career high", (await Lead(40)).Headline);

    [Theory]
    [InlineData("a season's log is missing")]
    [InlineData("a stored score differs from the log")]
    [InlineData("a stored game is missing")]
    [InlineData("he played before the archive starts")]
    [InlineData("he once scored as many")]
    [InlineData("too few games")]
    public async Task WithoutProofItIsOnlyASeasonHigh(string gap)
    {
        var first = logs[2021][0];
        switch (gap)
        {
            case "a season's log is missing":
                File.Delete(Path.Combine(dir.FullName, "log-2004.json"));
                logs.Remove(2004);
                break;
            case "a stored score differs from the log": logs[2021][0] = first with { Points = first.Points + 1 }; break;
            case "a stored game is missing": db.Games.Remove(await db.Games.SingleAsync(g => g.Id == first.GameId)); break;
            case "he played before the archive starts": logs[1996].Add(new("0029600001", new(1997, 1, 1), Sonics, Star, 5)); break;
            case "he once scored as many": Add(new(2022, 11, 1), 54); break;
            case "too few games":
                db.Games.RemoveRange(await db.Games.Where(g => g.Season.Year == 2021).ToListAsync());
                logs[2021].Clear();
                break;
        }
        Assert.Equal("Sam Rivers scored 54, topping a personal season high of 15", (await Lead(54)).Headline);
    }

    [Fact]
    public async Task ThisDayUsesTheBiggestProvenGameAndTheTeamsNameThen()
    {
        var edition = new DateOnly(2023, 12, 24);
        Add(new(1999, 12, 24), 41);
        Add(new(2001, 12, 24), 52);
        // Bigger, but this season's log disagrees. Then one from the day after, and one from this very date.
        var wrong = Add(new(2005, 12, 24), 60);
        logs[2005][0] = logs[2005][0] with { Points = 59 };
        Add(new(2003, 12, 25), 70);
        Add(edition, 80);
        await Save();
        var story = (await SeasonDesk.OnThisDay(db, edition, dir.FullName))!;
        Assert.Equal(("Sam Rivers scored 52 on this day in 2001", "BOS 76 · SEA 128"), (story.Headline, story.Result));
        Assert.StartsWith("Seattle beat Boston 128–76. Sam Rivers scored 52 points for Seattle", story.Article!.Summary);
        Assert.NotEqual(wrong.Id, story.GameId);

        // It prints with an edition that has nothing else, and never counts as a change of evidence.
        var quiet = Shortlist.Quiet(edition);
        var page = EditionStore.Public(new(quiet with { OnThisDay = story }, "A", "auto", "ready"), EditionSource.Nba);
        Assert.Equal((0, "complete", "2023-12-24-0020100001-on-this-day-7"), (page.Stories.Length, page.Status, page.OnThisDay!.Id));
        Assert.Equal(new DateOnly(2001, 12, 24), page.OnThisDay.Game!.GameDate);
        Assert.Equal("NBA box scores, checked against the NBA’s season player log.", Assert.Single(page.OnThisDay.Sources));
        Assert.Equal(EditionStore.VersionOf(quiet), EditionStore.VersionOf(quiet with { OnThisDay = story }));
    }

    [Fact]
    public async Task ABrokenPastLogCostsOnlyTheCareerClaim()
    {
        Add(Night, 54);
        await Save();
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "log-2004.json"), "[{");
        var paper = await SeasonDesk.Replay(db, logs[2023], Night.AddDays(1), EditionSource.Nba, dir.FullName);
        Assert.Equal("Sam Rivers scored 54, topping a personal season high of 15", paper.Stories[0].Headline);
    }

    [Fact]
    public void ACareerHighNeverRanksBelowTheSeasonHighItReplaces()
    {
        SeasonStory Told(SeasonAngle angle, int before, int games) => new(angle, ScoringWindow.Measure(Enumerable.Range(0, games)
            .Select(i => new PlayerLine($"{i:D4}", Night.AddDays(i - games), 1, 1, before)).Append(new("9999", Night, 1, 1, 34)), "9999")!,
            new(110, 2, 100), null, null, []);
        var (career, season) = (Told(SeasonAngle.Career, 25, 90), Told(SeasonAngle.High, 12, 10));
        Assert.True(career.Score < season.Score);
        var lead = SeasonPicks.From([career, season]).Lead!;
        Assert.Equal((SeasonAngle.Career, season.Score), (lead.Angle, lead.Score));
    }

    [Fact]
    public async Task ThisDaySkipsAGameWithoutAProvenLength()
    {
        var game = Add(new(2001, 12, 24), 52);
        foreach (var row in game.PlayerGameStats) row.Minutes = 40;
        Add(new(1999, 12, 24), 41);
        await Save();
        Assert.Equal("Sam Rivers scored 41 on this day in 1999", (await SeasonDesk.OnThisDay(db, new(2023, 12, 24), dir.FullName))!.Headline);
    }

    [Fact]
    public async Task ThisDayStaysEmptyWithoutABigProvenGame()
    {
        Add(new(1999, 12, 24), 39);
        Add(new(2004, 2, 29), 45);
        await Save();
        Assert.Null(await SeasonDesk.OnThisDay(db, new(2023, 12, 24), dir.FullName));
        Assert.Null(await SeasonDesk.OnThisDay(db, new(2023, 3, 1), dir.FullName));
        Assert.NotNull(await SeasonDesk.OnThisDay(db, new(2024, 2, 29), dir.FullName));
        File.Delete(Path.Combine(dir.FullName, "log-2003.json"));
        Assert.Null(await SeasonDesk.OnThisDay(db, new(2024, 2, 29), dir.FullName));
    }

    [Fact]
    public async Task PastLogsDownloadOnceNewestFirstAndOnlyWhole()
    {
        foreach (var file in dir.GetFiles()) file.Delete();
        using var http = new HttpClient();
        var nba = new PastClient(http) { Fail = "2020-21" };
        Assert.Equal(25, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        Assert.Equal(["2022-23", "2021-22", "2020-21"], nba.Asked);
        nba.Fail = null;
        nba.Short = "2015-16";
        Assert.Equal(20, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        Assert.False(File.Exists(Path.Combine(dir.FullName, "log-2015.json")));
        // The provider answers with a different season from the one asked for.
        (nba.Short, nba.Wrong) = (null, "1999-00");
        Assert.Equal(4, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        nba.Wrong = null;
        Assert.Equal(0, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        nba.Asked.Clear();
        Assert.Equal(0, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        Assert.Empty(nba.Asked);
        Assert.Equal(27, dir.GetFiles("log-*.json").Length);
    }

    [Fact]
    public void TheSiteAndThePaperUseTheSameFormerNames()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "nba-frontend"))) folder = folder.Parent!;
        var team = 0;
        var site = new List<(int, int, string, string, string)>();
        foreach (Match m in Regex.Matches(File.ReadAllText(Path.Combine(folder.FullName, "nba-frontend/src/lib/franchise.ts")),
            """(?<team>\d{10}): \[|\[(?<through>\d{4}), \{ fullName: "(?<full>[^"]+)", name: "(?<name>[^"]+)", abbreviation: "(?<abbr>[^"]+)" """.TrimEnd()))
            if (m.Groups["team"].Success) team = int.Parse(m.Groups["team"].Value);
            else site.Add((team, int.Parse(m.Groups["through"].Value), m.Groups["full"].Value[..^(m.Groups["name"].Length + 1)], m.Groups["name"].Value, m.Groups["abbr"].Value));
        Assert.Equal(site, Franchise.Former);
    }

    private sealed class PastClient(HttpClient http) : NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance)
    {
        public string? Fail, Short, Wrong;
        public List<string> Asked { get; } = [];

        public override Task<T?> GetAsync<T>(string endpoint, Dictionary<string, string>? parameters = null, CancellationToken ct = default) where T : default
        {
            var season = parameters!["Season"];
            Asked.Add(season);
            if (season == Fail) throw new HttpRequestException("Timed out.");
            var year = int.Parse(season[..4]) + (season == Wrong ? 1 : 0);
            return Task.FromResult((T?)(object)new LeagueGameFinderResponse { ResultSets = [new() {
                Headers = ["GAME_ID", "GAME_DATE", "TEAM_ID", "PLAYER_ID", "PTS"],
                RowSet = Enumerable.Range(1, season == Short ? 699 : 725).Select(i => new object[] { $"002{year % 100:D2}{i:D5}", $"{year}-12-01", 1, 1, 10 }
                    .Select(v => JsonSerializer.SerializeToElement(v)).ToList()).ToList() }] });
        }
    }
}
