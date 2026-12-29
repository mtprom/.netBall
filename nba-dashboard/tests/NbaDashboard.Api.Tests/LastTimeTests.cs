using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

// "Last time this happened" under a big game. A wrong "first since" is worse than none.
public class LastTimeTests : IAsyncLifetime
{
    private const int Rivers = 1, Lake = 2, Marsh = 3, Park = 4;
    private const int Thunder = 1610612760, Celtics = 1610612738, Lakers = 1610612747, Clippers = 1610612746;
    private static readonly DateOnly Night = new(2023, 12, 9);
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite("Data Source=:memory:").Options);
    private readonly Dictionary<int, List<PlayerLine>> logs = [];
    private readonly Dictionary<int, int> seasons = [];
    private string tonight = "";

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        foreach (var (id, city, name, code) in new[] { (Thunder, "Oklahoma City", "Thunder", "OKC"), (Celtics, "Boston", "Celtics", "BOS"),
            (Lakers, "Los Angeles", "Lakers", "LAL"), (Clippers, "LA", "Clippers", "LAC") })
            db.Teams.Add(new() { Id = id, City = city, Name = name, Abbreviation = code, Conference = "", Division = "" });
        foreach (var (id, first, last) in new[] { (Rivers, "Sam", "Rivers"), (Lake, "Alex", "Lake"), (Marsh, "Lou", "Marsh"), (Park, "Kit", "Park") })
            db.Players.Add(new() { Id = id, FirstName = first, LastName = last, TeamId = Thunder });
        foreach (var year in Enumerable.Range(1996, 28))
        {
            var season = new Season { Year = year };
            db.Seasons.Add(season);
            await db.SaveChangesAsync();
            (seasons[year], logs[year]) = (season.Id, []);
            Play(new(year, 12, 1), Line(Rivers, 12));
        }
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        dir.Delete(true);
    }

    private static (int, int, int, int, int) Line(int player, int points, int rebounds = 5, int assists = 5, int team = Thunder) =>
        (player, team, points, rebounds, assists);

    private Game Play(DateOnly day, params (int Player, int Team, int Points, int Rebounds, int Assists)[] lines) => Play(day, Celtics, lines);
    private Game Play(DateOnly day, int visitor, params (int Player, int Team, int Points, int Rebounds, int Assists)[] lines)
    {
        var year = day.Month >= 10 ? day.Year : day.Year - 1;
        var game = new Game { Id = $"002{year % 100:D2}{logs[year].DistinctBy(l => l.GameId).Count() + 1:D5}", SeasonId = seasons[year], Status = "Final",
            Date = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), HomeTeamId = lines.Select(l => l.Team).FirstOrDefault(t => t != visitor, Thunder), VisitorTeamId = visitor, HomeScore = 100, VisitorScore = 90 };
        foreach (var l in lines)
        {
            game.PlayerGameStats.Add(new() { GameId = game.Id, PlayerId = l.Player, TeamId = l.Team, Minutes = 40, Points = l.Points, Rebounds = l.Rebounds, Assists = l.Assists });
            logs[year].Add(new(game.Id, day, l.Team, l.Player, l.Points, l.Rebounds, l.Assists));
        }
        db.Games.Add(game);
        if (day == Night && tonight == "") tonight = game.Id;
        return game;
    }

    private async Task<string?> Told(int player = Rivers, string angle = "scoring")
    {
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        foreach (var (year, log) in logs.Where(l => l.Key < 2023))
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"log-{year}.json"), JsonSerializer.Serialize(log));
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"season-{Night:yyyy-MM-dd}.json"), JsonSerializer.Serialize(logs[2023]));
        var list = new Shortlist(Night.AddDays(1), null, [new(tonight, angle, "Headline", "Result", 1, player, LastTime: "stale")]);
        return (await SeasonDesk.LastTimes(db, list, dir.FullName)).Stories[0].LastTime;
    }

    [Fact]
    public async Task NamesTheMostRecentGameAcrossSeasonsUnderTheTeamNamesOfThatTime()
    {
        Play(new(2003, 2, 1), Line(Marsh, 58));
        Play(new(2006, 1, 14), Line(Lake, 52));
        Play(Night, Line(Rivers, 54));
        Assert.Equal("This was the first regular-season 50-point game since January 14, 2006, when Alex Lake had 52 points for Seattle against Boston.", await Told());
    }

    [Fact]
    public async Task ALineWithReboundsIsComparedOnBothAndPrintsBoth()
    {
        // More points, but not the rebounds. Then the rebounds, but not the points.
        Play(new(2023, 1, 2), Line(Lake, 49, 14));
        Play(new(2023, 1, 3), Line(Lake, 39, 22));
        Play(new(2022, 1, 2), Line(Lake, 41, 15));
        Play(Night, Line(Rivers, 44, 17));
        Assert.Equal("Sam Rivers had 44 points and 17 rebounds. This was the first regular-season 40-point, 15-rebound game since January 2, 2022, " +
            "when Alex Lake had 41 points and 15 rebounds for Oklahoma City against Boston.", await Told());
    }

    [Fact]
    public async Task AFortyPointGameIsComparedWithinTheTeam()
    {
        Play(new(2023, 12, 5), Lakers, Line(Lake, 47, team: Celtics));
        Play(new(2023, 3, 5), Line(Lake, 40));
        Play(Night, Line(Rivers, 41));
        Assert.Equal("This was the first regular-season 40-point game for Oklahoma City since March 5, 2023, when Alex Lake had 40 points against Boston.", await Told());
    }

    [Fact]
    public async Task TwoOnTheSameEarlierNightAreBothNamed()
    {
        Play(new(2022, 1, 2), Line(Lake, 50));
        Play(new(2022, 1, 2), Clippers, Line(Marsh, 55, team: Lakers));
        Play(Night, Line(Rivers, 51));
        Assert.Equal("This was the first regular-season 50-point game since January 2, 2022, when Lou Marsh had 55 points for the Los Angeles Lakers against the LA Clippers, " +
            "and Alex Lake had 50 points for Oklahoma City against Boston.", await Told());
    }

    [Fact]
    public async Task ThreeOnTheSameEarlierNightAreCounted()
    {
        Play(new(2022, 1, 2), Line(Lake, 50), Line(Marsh, 52), Line(Park, 50, team: Celtics));
        Play(Night, Line(Rivers, 51));
        Assert.Equal("This was the first regular-season 50-point game since January 2, 2022, when three players did it.", await Told());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TwoOnTheSameNightNeverClaimToBeTheOnlyOne(bool sameGame)
    {
        Play(new(2022, 1, 2), Line(Lake, 50));
        if (sameGame) Play(Night, Line(Rivers, 51), Line(Marsh, 60, team: Celtics));
        else
        {
            Play(Night, Line(Rivers, 51));
            Play(Night, Clippers, Line(Marsh, 60, team: Lakers));
        }
        Assert.Equal("This was one of two regular-season 50-point games that night, the first since January 2, 2022, when Alex Lake had 50 points for Oklahoma City against Boston.", await Told());
    }

    [Fact]
    public async Task ThePlayersOwnEarlierGameSaysSo()
    {
        Play(new(2022, 1, 2), Line(Lake, 50));
        Play(new(2023, 12, 7), Line(Rivers, 53));
        Play(Night, Line(Rivers, 51));
        Assert.Equal("This was the first regular-season 50-point game since his own 53 points for Oklahoma City against Boston on December 7, 2023.", await Told());
    }

    [Fact]
    public async Task WithNoEarlierGameItSaysHowFarBackTheFilesGo()
    {
        Play(Night, Line(Rivers, 71));
        Assert.Equal("This was the first regular-season 70-point game since at least 1996-97, the earliest season on file.", await Told());
        // The same silence is no proof for one team, which may have joined the league later.
        var row = await db.PlayerGameStats.SingleAsync(p => p.GameId == tonight);
        row.Points = 45;
        logs[2023][^1] = logs[2023][^1] with { Points = 45 };
        Assert.Null(await Told());
    }

    [Theory]
    [InlineData("a season's log is missing")]
    [InlineData("a stored season is missing")]
    [InlineData("one ordinary game in between is not stored")]
    [InlineData("a stored game in between is not in the log")]
    [InlineData("the log has a big game that the box score disagrees with")]
    [InlineData("the box score has a big game that the log disagrees with")]
    [InlineData("the earlier game's points differ")]
    [InlineData("tonight's points differ")]
    [InlineData("a game in between is not final")]
    [InlineData("a log is unreadable")]
    [InlineData("the earlier player has no name")]
    public async Task AnyGapOrDisagreementLeavesTheLineOut(string gap)
    {
        var old = Play(new(2019, 1, 2), Line(Lake, 50));
        var plain = Play(new(2021, 1, 5), Line(Marsh, 20));
        Play(Night, Line(Rivers, 51));
        Assert.NotNull(await Told());
        async Task Set(string id, int points) => await db.PlayerGameStats.Where(p => p.GameId == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Points, points));
        switch (gap)
        {
            case "a season's log is missing": File.Delete(Path.Combine(dir.FullName, "log-2021.json")); logs.Remove(2021); break;
            case "a stored season is missing": await db.Games.Where(g => g.SeasonId == seasons[2021]).ExecuteDeleteAsync(); break;
            case "one ordinary game in between is not stored": await db.Games.Where(g => g.Id == plain.Id).ExecuteDeleteAsync(); break;
            case "a stored game in between is not in the log": logs[2020].RemoveAll(l => l.GameId == plain.Id); break;
            case "the log has a big game that the box score disagrees with": logs[2020][^1] = logs[2020][^1] with { Points = 50 }; break;
            case "the box score has a big game that the log disagrees with": await Set(plain.Id, 50); break;
            case "the earlier game's points differ": await Set(old.Id, 52); break;
            case "tonight's points differ": await Set(tonight, 52); break;
            case "a game in between is not final": await db.Games.Where(g => g.Id == plain.Id).ExecuteUpdateAsync(s => s.SetProperty(g => g.Status, "Scheduled")); break;
            case "a log is unreadable": logs.Remove(2021); await File.WriteAllTextAsync(Path.Combine(dir.FullName, "log-2021.json"), "[{"); break;
            case "the earlier player has no name": await db.Players.Where(p => p.Id == Lake).ExecuteUpdateAsync(s => s.SetProperty(p => p.FirstName, "").SetProperty(p => p.LastName, "")); break;
        }
        Assert.Null(await Told());
    }

    [Fact]
    public async Task AGapBeforeTheEarlierGameDoesNotMatter()
    {
        logs.Remove(2010);
        Play(new(2022, 1, 2), Line(Lake, 50));
        Play(Night, Line(Rivers, 51));
        Assert.Contains("January 2, 2022", await Told());
    }

    [Fact]
    public async Task MissingReboundsStopOnlyTheClaimsThatNeedThem()
    {
        Play(new(2021, 1, 2), Line(Lake, 52, 16));
        Play(new(2022, 1, 2), Line(Lake, 45));
        logs[2021][^1] = logs[2021][^1] with { Rebounds = null };
        var game = Play(Night, Line(Rivers, 51, 16));
        Assert.Null(await Told());
        logs[2023][^1] = logs[2023][^1] with { Rebounds = 3 };
        await db.PlayerGameStats.Where(p => p.GameId == game.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Rebounds, 3));
        Assert.Contains("50-point game since January 2, 2021", await Told());
    }

    [Theory]
    [InlineData(39, 19, 19, null)]
    [InlineData(83, 30, 30, "80-point game")]
    [InlineData(52, 12, 11, "50-point game with 10 rebounds and 10 assists")]
    [InlineData(45, 21, 11, "40-point game with 10 rebounds and 10 assists")]
    [InlineData(45, 21, 9, "40-point, 20-rebound game")]
    [InlineData(55, 16, 3, "40-point, 15-rebound game")]
    [InlineData(31, 20, 3, "30-point, 20-rebound game")]
    [InlineData(55, 14, 3, "50-point game")]
    [InlineData(40, 14, 9, "40-point game")]
    public void AGameGetsTheFirstComparisonItReaches(int points, int rebounds, int assists, string? games) =>
        Assert.Equal(games, Milestone.Of(new("1", Night, 1, 1, points, rebounds, assists))?.Games);

    [Fact]
    public async Task ASlumpGetsNoLineAndAnOldOneIsCleared()
    {
        Play(new(2022, 1, 2), Line(Lake, 50));
        Play(Night, Line(Rivers, 51));
        Assert.Null(await Told(angle: "slump"));
    }

    [Fact]
    public async Task TeamStoriesAreLookedUpEvenWithoutALeadAndOrdinaryOnesSayNothing()
    {
        Play(new(2023, 3, 5), Line(Lake, 40));
        Play(Night, Line(Rivers, 41), Line(Park, 24, team: Celtics));
        Assert.NotNull(await Told());
        Story Report(int? player) => new(tonight, "report", "Headline", "Result", 0, player, LastTime: "stale");
        var list = new Shortlist(Night.AddDays(1), "No lead.", [], Teams: [Report(Rivers), Report(Park), Report(null)]);
        var teams = (await SeasonDesk.LastTimes(db, list, dir.FullName)).Teams!;
        Assert.Contains("40-point game for Oklahoma City since March 5, 2023", teams[0].LastTime);
        Assert.Equal([null, null], teams[1..].Select(t => t.LastTime));
        File.Delete(Path.Combine(dir.FullName, $"season-{Night:yyyy-MM-dd}.json"));
        Assert.All((await SeasonDesk.LastTimes(db, list, dir.FullName)).Teams!, t => Assert.Null(t.LastTime));
    }

    [Fact]
    public void TheLineIsPrintedWithItsSourceAndIsNotNewEvidence()
    {
        var article = new StoryArticle("Boston", "Summary.", [], null, new("T", "S", ["A"], [["x"]], null), false);
        var story = new Story("1", "scoring", "Headline", "Result", 1, Rivers, 51, Article: article, LastTime: "This was the first.");
        var list = new Shortlist(Night, null, [story], Finals: []);
        var printed = EditionStore.Public(new(list, "A", "auto", "ready"), EditionSource.Nba).Stories[0];
        Assert.Equal("This was the first.", printed.LastTime);
        Assert.Contains("season player logs", printed.Sources[1]);
        Assert.Equal(EditionStore.VersionOf(list), EditionStore.VersionOf(list with { Stories = [story with { LastTime = null }] }));
    }

    [Fact]
    public async Task ALogKeptWithoutReboundsIsFetchedAgainOnce()
    {
        using var http = new HttpClient();
        var nba = new LogClient(http);
        foreach (var year in Enumerable.Range(1996, 27))
            await File.WriteAllTextAsync(Path.Combine(dir.FullName, $"log-{year}.json"), """[{"GameId":"0020000001","Date":"2000-12-01","TeamId":1,"PlayerId":1,"Points":10}]""");
        Assert.Equal(0, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        Assert.Equal(27, nba.Asked);
        Assert.Equal(0, await SeasonDesk.KeepPastLogs(nba, Night, dir.FullName));
        Assert.Equal(27, nba.Asked);
        var log = JsonSerializer.Deserialize<PlayerLine[]>(await File.ReadAllTextAsync(Path.Combine(dir.FullName, "log-2005.json")))!;
        Assert.Equal((10, 7, 3), (log[0].Points, log[0].Rebounds, log[0].Assists));
    }

    private sealed class LogClient(HttpClient http) : NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance)
    {
        public int Asked { get; private set; }
        public override Task<T?> GetAsync<T>(string endpoint, Dictionary<string, string>? parameters = null, CancellationToken ct = default) where T : default
        {
            Asked++;
            var year = int.Parse(parameters!["Season"][..4]);
            return Task.FromResult((T?)(object)new LeagueGameFinderResponse { ResultSets = [new() {
                Headers = ["GAME_ID", "GAME_DATE", "TEAM_ID", "PLAYER_ID", "PTS", "REB", "AST"],
                RowSet = Enumerable.Range(1, 725).Select(i => new object[] { $"002{year % 100:D2}{i:D5}", $"{year}-12-01", 1, 1, 10, 7, 3 }
                    .Select(v => JsonSerializer.SerializeToElement(v)).ToList()).ToList() }] });
        }
    }
}
