using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Live;
using NbaDashboard.Api.Tests.Fixtures;
using NbaDashboard.Api.Tests.Helpers;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Jobs;

namespace NbaDashboard.Api.Tests;

/// <summary>The v3 feeds. Every game, score and reply here is invented, in the documented format.</summary>
public sealed class LiveFeedTests : IDisposable
{
    private const int Celtics = TestDataSeeder.CelticsId, Lakers = TestDataSeeder.LakersId;
    private const string Id = "0029900001";
    // 9 PM Eastern on a winter night.
    private static readonly DateTimeOffset Evening = new(2027, 1, 13, 2, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2027, 1, 12);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = Evening;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Nba() : NbaStatsClient(new HttpClient(), NullLogger<NbaStatsClient>.Instance)
    {
        public Func<string, object?> Answer { get; set; } = _ => null;
        public List<string> Calls { get; } = [];
        public Task Pause { get; set; } = Task.CompletedTask;
        public override async Task<T?> GetAsync<T>(string endpoint, Dictionary<string, string>? parameters = null, CancellationToken ct = default) where T : default
        {
            lock (Calls) Calls.Add(endpoint);
            await Pause;
            return (T?)(Answer(endpoint) is JsonNode node ? JsonSerializer.SerializeToElement(node) : Answer(endpoint));
        }
        public int Count(string endpoint) { lock (Calls) return Calls.Count(c => c == endpoint); }
    }

    private readonly Clock _clock = new();
    private readonly Nba _nba = new();
    private readonly TestWebApplicationFactory _factory = new();
    private WebApplicationFactory<Program>? _host;

    public void Dispose()
    {
        _host?.Dispose();
        _factory.Dispose();
    }

    private HttpClient Site(bool on = true)
    {
        _host ??= _factory.WithWebHostBuilder(b => b.UseSetting("NbaStats:LiveFeed", on ? "true" : "false").ConfigureServices(s =>
        {
            s.AddSingleton<TimeProvider>(_clock);
            s.AddSingleton<NbaStatsClient>(_nba);
        }));
        return _host.CreateClient();
    }

    private static JsonObject Team(int id, int score, params int[] periods) => new()
    {
        ["teamId"] = id, ["score"] = score,
        ["periods"] = new JsonArray(periods.Select((p, i) => (JsonNode)new JsonObject { ["period"] = i + 1, ["periodType"] = i < 4 ? "REGULAR" : "OVERTIME", ["score"] = p }).ToArray()),
    };

    private static JsonObject Game(int status, string text, JsonObject home, JsonObject away, int period = 0, string clock = "", string tip = "2027-01-13T00:30:00Z", string id = Id) => new()
    {
        ["gameId"] = id, ["gameStatus"] = status, ["gameStatusText"] = text, ["period"] = period, ["gameClock"] = clock,
        ["gameTimeUTC"] = tip, ["isNeutral"] = true, ["homeTeam"] = home, ["awayTeam"] = away,
    };

    private static JsonObject Board(DateOnly day, params JsonNode[] games) => new()
    {
        ["scoreboard"] = new JsonObject { ["gameDate"] = $"{day:yyyy-MM-dd}", ["games"] = new JsonArray(games) },
    };

    private static JsonObject Third(string id = Id) => Game(2, "Q3 7:38", Team(Celtics, 70, 30, 25, 15, 0), Team(Lakers, 66, 20, 30, 16, 0), 3, "PT07M38.00S", id: id);
    private static ProviderGame? Read(JsonObject game) => ProviderFeed.ReadScoreboard(JsonSerializer.SerializeToElement(Board(Day, game)), Day)?.Games.SingleOrDefault();

    // ─── Reading the replies ───

    [Fact]
    public void ReadsAGameUnderWay()
    {
        var game = Read(Third())!;

        Assert.Equal(("In Progress", 3, "7:38", 70, 66, true), (game.Status, game.Period, game.Clock, game.HomeScore, game.VisitorScore, game.NeutralSite));
        Assert.Equal(new DateTime(2027, 1, 13, 0, 30, 0, DateTimeKind.Utc), game.Tipoff);
        // The fourth quarter is listed with zeros before it starts.
        Assert.Equal([30, 25, 15], game.HomePeriods);
        Assert.Equal([20, 30, 16], game.VisitorPeriods);
    }

    [Theory]
    [InlineData("PT00M38.20S", "Q3 :38.2", "0:38")]
    [InlineData("PT00M00.40S", "Q2 :00.4", "0:01")]
    [InlineData("PT00M00.00S", "Q2 0:00", "0:00")]
    [InlineData("PT12M00.00S", "Q3 12:00", "12:00")]
    [InlineData("", "Halftime", "0:00")]
    [InlineData("", "End of 3rd Qtr", "0:00")]
    [InlineData("", "Q3", null)]
    [InlineData("7:38", "Q3", null)]
    public void ReadsTheClock(string clock, string text, string? expected)
    {
        var game = Third();
        (game["gameClock"], game["gameStatusText"]) = (clock, text);
        Assert.Equal(expected, Read(game)!.Clock);
    }

    [Fact]
    public void ReadsScheduledPostponedAndUntimedGames()
    {
        var soon = Read(Game(1, "7:30 pm ET", Team(Celtics, 0), Team(Lakers, 0)))!;
        Assert.Equal(("Scheduled", (int?)null, (int?)null, (string?)null), (soon.Status, soon.HomeScore, soon.Period, soon.Clock));
        Assert.Equal("Postponed", Read(Game(1, "PPD", Team(Celtics, 0), Team(Lakers, 0)))!.Status);
        Assert.Null(Read(Game(1, "TBD", Team(Celtics, 0), Team(Lakers, 0)))!.Tipoff);
        Assert.Null(Read(Game(1, "", Team(Celtics, 0), Team(Lakers, 0), tip: "2027-01-12T05:00:00Z"))!.Tipoff);
    }

    [Fact]
    public void KeepsOvertimeAndDropsPeriodsThatCannotBeRight()
    {
        var overtime = Read(Game(3, "Final/OT", Team(Celtics, 110, 25, 25, 25, 25, 10), Team(Lakers, 105, 30, 20, 25, 25, 5), 5))!;
        Assert.Equal([25, 25, 25, 25, 10], overtime.HomePeriods);

        Assert.Empty(Read(Game(3, "Final", Team(Celtics, 101, 25, 25, 25, 25), Team(Lakers, 90, 30, 20, 20, 20), 4))!.HomePeriods);
        Assert.Empty(Read(Game(3, "Final", Team(Celtics, 75, 25, 25, 25), Team(Lakers, 70, 30, 20, 20), 4))!.HomePeriods);
        Assert.Empty(Read(Game(3, "Final/OT", Team(Celtics, 111, 26, 25, 25, 25, 10), Team(Lakers, 105, 30, 20, 25, 25, 5), 5))!.HomePeriods);
    }

    [Fact]
    public void AnOddFieldNeverSpoilsTheRest()
    {
        var game = Third();
        game["isNeutral"] = "maybe";
        game["gameTimeUTC"] = 7;
        ((JsonObject)game["homeTeam"]!)["periods"] = "none";
        var read = Read(game)!;
        Assert.Equal((70, (bool?)null, (DateTime?)null), (read.HomeScore, read.NeutralSite, read.Tipoff));
        Assert.Empty(read.HomePeriods);

        var level = Game(3, "Final", Team(Celtics, 90), Team(Lakers, 90), 4, id: "0029900002");
        var slate = ProviderFeed.ReadScoreboard(JsonSerializer.SerializeToElement(Board(Day, Third(), level)), Day)!;
        Assert.Equal(Id, Assert.Single(slate.Games).Id);
        Assert.False(slate.AllRead);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"scoreboard":{"gameDate":"2027-01-12"}}""")]
    [InlineData("""{"scoreboard":{"gameDate":"2027-01-11","games":[]}}""")]
    [InlineData("""{"scoreboard":{"gameDate":"2027-01-12","games":[7]}}""")]
    public void AnUnreadableScoreboardIsNotAnEmptyDay(string json)
    {
        Assert.Null(ProviderFeed.ReadScoreboard(JsonSerializer.Deserialize<JsonElement>(json), Day));
        Assert.Empty(ProviderFeed.ReadScoreboard(JsonSerializer.SerializeToElement(Board(Day)), Day)!.Games);
    }

    // ─── The game page ───

    private async Task<JsonElement> Detail(HttpClient site) => JsonDocument.Parse(await site.GetStringAsync($"/api/games/{Id}")).RootElement;

    [Fact]
    public async Task Game_ServesAGameUnderWayWithTheTimeItWasRead()
    {
        _nba.Answer = _ => Board(Day, Third());
        var game = await Detail(Site());

        Assert.Equal("In Progress", game.GetProperty("status").GetString());
        Assert.Equal("2027-01-12", game.GetProperty("gameDate").GetString());
        Assert.Equal("7:38", game.GetProperty("clock").GetString());
        Assert.Equal(3, game.GetProperty("homePeriods").GetArrayLength());
        Assert.True(game.GetProperty("neutralSite").GetBoolean());
        Assert.Equal(Evening.UtcDateTime, game.GetProperty("updatedAt").GetDateTime());
        Assert.Equal(JsonValueKind.Null, game.GetProperty("overtimes").ValueKind);
        // The slate had the quarters, so nothing else was asked for.
        Assert.Equal(["scoreboardv3"], _nba.Calls);
    }

    [Fact]
    public async Task Game_TakesQuartersFromTheSummaryWhenTheSlateHasNone()
    {
        var bare = Third();
        ((JsonObject)bare["homeTeam"]!).Remove("periods");
        var summary = Game(2, "Q3 7:01", Team(Celtics, 72, 30, 25, 17), Team(Lakers, 66, 20, 30, 16), 3, "PT07M01.00S");
        summary.Remove("isNeutral");
        summary["arena"] = new JsonObject { ["arenaName"] = "Example Arena" };
        _nba.Answer = endpoint => endpoint == "scoreboardv3" ? Board(Day, bare.DeepClone()) : new JsonObject { ["boxScoreSummary"] = summary.DeepClone() };
        var site = Site();
        await Detail(site);
        await Until(() => _nba.Count("boxscoresummaryv3") == 1);

        var game = await Eventually(() => Detail(site), g => g.GetProperty("homePeriods").GetArrayLength() == 3);

        // Score, clock and quarters all come from the same reading.
        Assert.Equal((72, "7:01", "Example Arena"), (game.GetProperty("homeScore").GetInt32(), game.GetProperty("clock").GetString(), game.GetProperty("arena").GetString()));
        Assert.True(game.GetProperty("neutralSite").GetBoolean());
        Assert.Equal(1, _nba.Count("boxscoresummaryv3"));
    }

    [Fact]
    public async Task Game_KeepsTheLastScoreAndItsTimeWhenTheFeedFails()
    {
        _nba.Answer = _ => Board(Day, Third());
        var site = Site();
        await Detail(site);

        _nba.Answer = _ => throw new HttpRequestException("down");
        _clock.Now += TimeSpan.FromMinutes(10);
        await Detail(site);
        await Until(() => _nba.Calls.Count == 2);
        for (var i = 0; i < 5; i++) await Detail(site);
        var game = await Detail(site);

        Assert.Equal(70, game.GetProperty("homeScore").GetInt32());
        Assert.Equal(Evening.UtcDateTime, game.GetProperty("updatedAt").GetDateTime());
        // A failure is not retried at once, however many people are reading.
        Assert.Equal(2, _nba.Calls.Count);
    }

    [Fact]
    public async Task Game_IsNotFoundWhenUnlistedOrNotStarted()
    {
        _nba.Answer = _ => Board(Day, Game(1, "9:30 pm ET", Team(Celtics, 0), Team(Lakers, 0)));
        var site = Site();
        Assert.Equal(HttpStatusCode.NotFound, (await site.GetAsync($"/api/games/{Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await site.GetAsync("/api/games/0029900099")).StatusCode);
        Assert.Equal(["scoreboardv3"], _nba.Calls);
    }

    [Fact]
    public async Task Game_IsNotFoundWhenTheFeedHasNeverAnswered()
    {
        _nba.Answer = _ => throw new HttpRequestException("down");
        Assert.Equal(HttpStatusCode.NotFound, (await Site().GetAsync($"/api/games/{Id}")).StatusCode);
    }

    [Fact]
    public async Task Off_AsksForNothing()
    {
        var today = Tonight();
        _nba.Answer = endpoint => endpoint == "scoreboardv2" ? OldBoard("Final") : Board(today, Third());
        var site = Site(on: false);
        Assert.Equal(HttpStatusCode.NotFound, (await site.GetAsync($"/api/games/{Id}")).StatusCode);
        Assert.False((await First(site)).TryGetProperty("neutralSite", out _));
        Assert.Equal(["scoreboardv2"], _nba.Calls);
    }

    [Fact]
    public async Task Game_PastMidnightStillBelongsToTheNightBefore()
    {
        _clock.Now = new(2027, 1, 13, 6, 10, 0, TimeSpan.Zero);
        _nba.Answer = _ => Board(Day, Third());
        Assert.Equal("2027-01-12", (await Detail(Site())).GetProperty("gameDate").GetString());
    }

    // ─── Today's list ───

    private static ScoreboardV2Response OldBoard(string status)
    {
        static JsonElement Cell(object value) => JsonSerializer.SerializeToElement(value);
        return new()
        {
            ResultSets =
            [
                new()
                {
                    Name = "GameHeader", Headers = ["GAME_ID", "GAME_STATUS_TEXT", "HOME_TEAM_ID", "VISITOR_TEAM_ID", "ARENA_NAME", "GAME_DATE_EST"],
                    RowSet = [[Cell(Id), Cell(status), Cell(Celtics), Cell(Lakers), Cell("Example Arena"), Cell($"{NbaCalendar.Today():yyyy-MM-dd}T00:00:00")]],
                },
            ],
        };
    }

    /// <summary>The list uses the real date, so the clock follows it at 9 PM Eastern.</summary>
    private DateOnly Tonight()
    {
        var today = NbaCalendar.Today();
        _clock.Now = TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(new TimeOnly(21, 0)), NbaCalendar.Eastern);
        return today;
    }

    private static async Task<JsonElement> First(HttpClient site) =>
        JsonDocument.Parse(await site.GetStringAsync("/api/games/upcoming")).RootElement[0].GetProperty("game");

    /// <summary>The worker's copy of the older scoreboard.</summary>
    private void Save(string status, DateTime at)
    {
        using var scope = _host!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.CachedScoreboards.Add(new CachedScoreboard { Date = NbaCalendar.Today(), PayloadJson = JsonSerializer.Serialize(OldBoard(status)), FetchedAt = at });
        db.SaveChanges();
    }

    [Fact]
    public async Task Upcoming_AddsWhatTheOlderScoreboardCannotSay()
    {
        var today = Tonight();
        _nba.Answer = _ => Board(today, Game(1, "PPD", Team(Celtics, 0), Team(Lakers, 0)));
        var site = Site();
        // The older list is the newer of the two, and calls a postponed game "In Progress".
        Save("PPD", DateTime.UtcNow.AddMinutes(10));
        _clock.Now = DateTimeOffset.UtcNow;
        await First(site);

        var game = await Eventually(() => First(site), g => g.TryGetProperty("neutralSite", out _));

        Assert.Equal("Postponed", game.GetProperty("status").GetString());
        Assert.Equal("Example Arena", game.GetProperty("arena").GetString());
        Assert.True(game.TryGetProperty("tipoff", out _));
        Assert.Equal(["scoreboardv3"], _nba.Calls);
    }

    private static List<UpcomingGameDto> OlderList(string status, int home, int visitor) =>
        [new() { Game = new() { Id = Id, Status = status, HomeTeamId = Celtics, VisitorTeamId = Lakers, HomeScore = home, VisitorScore = visitor } }];

    private async Task<LiveGames> Live(params JsonNode[] games)
    {
        _nba.Answer = _ => Board(Day, games.Select(g => g.DeepClone()).ToArray());
        Site();
        var live = _host!.Services.GetRequiredService<LiveGames>();
        Assert.NotNull(await live.SlateAsync(Day, default));
        return live;
    }

    [Fact]
    public async Task Upcoming_NewerScoresWinAndAFinalIsNeverUndone()
    {
        var live = await Live(Third());
        GameDto Add(string status, int home, int visitor, int minutesLater) =>
            live.AddTo(OlderList(status, home, visitor), Day, Evening.UtcDateTime.AddMinutes(minutesLater))[0].Game;

        Assert.Equal((70, "In Progress"), (Add("In Progress", 60, 58, -5).HomeScore, Add("Scheduled", 0, 0, -5).Status));
        Assert.Equal(75, Add("In Progress", 75, 70, 1).HomeScore);
        Assert.Equal(("Final", 99, (bool?)true), (Add("Final", 99, 90, -5).Status, Add("Final", 99, 90, -5).HomeScore, Add("Final", 99, 90, -5).NeutralSite));

        // An old reading still knows the court, not the score.
        _nba.Answer = _ => throw new HttpRequestException("down");
        _clock.Now += TimeSpan.FromMinutes(25);
        var old = Add("In Progress", 60, 58, -5);
        Assert.Equal((60, (bool?)true), (old.HomeScore, old.NeutralSite));
    }

    [Fact]
    public async Task Upcoming_UsesTheNewListWithoutAskingTheOlderScoreboard()
    {
        var today = Tonight();
        _nba.Answer = endpoint => endpoint == "scoreboardv2" ? throw new HttpRequestException("gone") : Board(today, Third());
        Assert.Equal(70, (await First(Site())).GetProperty("homeScore").GetInt32());
        Assert.Equal(["scoreboardv3"], _nba.Calls);
    }

    [Fact]
    public async Task Upcoming_NeverShowsAShortList()
    {
        var today = Tonight();
        _nba.Answer = endpoint => endpoint == "scoreboardv2" ? throw new HttpRequestException("gone") : Board(today, Third(), new JsonObject());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Site().GetAsync("/api/games/upcoming")).StatusCode);
    }

    [Fact]
    public async Task AGarbledGameKeepsItsLastReadingAndTime()
    {
        var live = await Live(Third());
        var garbled = Third();
        ((JsonObject)garbled["homeTeam"]!).Remove("score");
        _nba.Answer = _ => Board(Day, garbled.DeepClone(), Game(1, "10:30 pm ET", Team(1, 0), Team(2, 0), id: "0029900002", tip: "2027-01-13T03:30:00Z"));
        _clock.Now += TimeSpan.FromMinutes(2);
        await live.FindAsync(Id, default);
        for (var i = 0; i < 200 && await live.SlateAsync(Day, default) != null; i++) await Task.Delay(10);

        var reading = await live.FindAsync(Id, default);
        Assert.Equal((70, Evening.UtcDateTime), (reading!.Value.HomeScore, reading.At));
        Assert.Null(await live.SlateAsync(Day, default));
    }

    [Fact]
    public async Task AFinalSurvivesOneLaggingReplyButNotACorrection()
    {
        var final = Game(3, "Final", Team(Celtics, 101, 25, 25, 25, 26), Team(Lakers, 99, 25, 25, 25, 24), 4);
        var live = await Live(final, Third("0029900002"));
        _nba.Answer = _ => Board(Day, Third(), Third("0029900002"));

        // The other game's time shows that the lagging reply has been read.
        async Task<string> After(int minutes)
        {
            _clock.Now += TimeSpan.FromMinutes(minutes);
            await live.FindAsync(Id, default);
            for (var i = 0; i < 200 && (await live.FindAsync("0029900002", default))!.At != _clock.Now.UtcDateTime; i++) await Task.Delay(10);
            Assert.Equal(_clock.Now.UtcDateTime, (await live.FindAsync("0029900002", default))!.At);
            return (await live.FindAsync(Id, default))!.Value.Status;
        }

        Assert.Equal("Final", await After(2));
        Assert.Equal("Final", (await live.SlateAsync(Day, default))!.Single(g => g.Id == Id).Status);
        Assert.Equal("In Progress", await After(4));
    }

    [Fact]
    public async Task AScheduledReadingNeverHidesAScore()
    {
        var live = await Live(Game(1, "9:30 pm ET", Team(Celtics, 0), Team(Lakers, 0)));
        var game = live.AddTo(OlderList("In Progress", 60, 58), Day, Evening.UtcDateTime.AddMinutes(-5))[0].Game;
        Assert.Equal(("In Progress", 60), (game.Status, game.HomeScore));
    }

    [Fact]
    public async Task ManyVisitorsShareOneRequestAndSummariesGoOneAtATime()
    {
        JsonObject Bare(string id)
        {
            var game = Third(id);
            ((JsonObject)game["homeTeam"]!).Remove("periods");
            return game;
        }
        var ids = Enumerable.Range(1, 5).Select(i => $"002990000{i}").ToArray();
        _nba.Answer = endpoint => endpoint == "scoreboardv3" ? Board(Day, ids.Select(Bare).ToArray<JsonNode>()) : null;
        var gate = new TaskCompletionSource();
        _nba.Pause = gate.Task;
        Site();
        var live = _host!.Services.GetRequiredService<LiveGames>();
        var visits = Enumerable.Range(0, 40).Select(i => live.FindAsync(ids[i % 5], default)).ToList();
        await Until(() => _nba.Calls.Count == 1);
        // The slate is answered. The first summary now hangs, and the others must queue behind it.
        var summaries = new TaskCompletionSource();
        _nba.Pause = summaries.Task;
        gate.SetResult();
        Assert.All(await Task.WhenAll(visits), Assert.NotNull);
        await Until(() => _nba.Count("boxscoresummaryv3") == 1);
        summaries.SetResult();
        await Until(() => _nba.Count("boxscoresummaryv3") == 5);
        Assert.Equal(1, _nba.Count("scoreboardv3"));
    }

    [Fact]
    public async Task AfterAQuietSpellTheFirstVisitorWaitsForAFreshList()
    {
        var live = await Live(Third());
        _clock.Now += TimeSpan.FromMinutes(40);
        Assert.NotNull(await live.SlateAsync(Day, default));
        Assert.Equal(2, _nba.Calls.Count);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
        await Task.Delay(30);
    }

    private static async Task<JsonElement> Eventually(Func<Task<JsonElement>> load, Func<JsonElement, bool> ready)
    {
        var value = await load();
        for (var i = 0; i < 200 && !ready(value); i++)
        {
            await Task.Delay(10);
            value = await load();
        }
        Assert.True(ready(value), value.GetRawText());
        return value;
    }

    // ─── The nightly job ───

    private async Task<(AppDbContext Db, Game Game)> Yesterday(IServiceScope scope)
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var game = new Game
        {
            Id = Id, SeasonId = db.Seasons.Single().Id, Status = "Final", HomeTeamId = Celtics, VisitorTeamId = Lakers, HomeScore = 100, VisitorScore = 90,
            Date = NbaCalendar.Today().AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        };
        db.Games.Add(game);
        await db.SaveChangesAsync();
        return (db, game);
    }

    private SyncGameFactsJob Job(AppDbContext db, bool on = true) => new(_nba, db,
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NbaStats:LiveFeed"] = on ? "true" : "false" }).Build(),
        NullLogger<SyncGameFactsJob>.Instance);

    private static JsonObject Finished(params int[] home) => Game(3, "Final", Team(Celtics, home.Sum(), home), Team(Lakers, 90, 30, 20, 20, 20), 4);

    [Fact]
    public async Task Job_StoresQuartersOnceAndTheGamePageServesThem()
    {
        var site = Site();
        using var scope = _host!.Services.CreateScope();
        var (db, game) = await Yesterday(scope);
        _nba.Answer = endpoint => endpoint == "scoreboardv3" ? null : new JsonObject { ["boxScoreSummary"] = Finished(25, 25, 25, 25) };

        await Job(db, on: false).RunAsync();
        Assert.Empty(_nba.Calls);
        await Job(db).RunAsync();
        await Job(db).RunAsync();
        Assert.Equal(["scoreboardv3", "boxscoresummaryv3"], _nba.Calls);

        // Quarters alone are not everything. The neutral site is asked for again, and a lost answer erases nothing.
        var row = await db.SyncStates.SingleAsync(s => s.Key == StoredGameFacts.Key(Id));
        row.Value = (StoredGameFacts.Read(row, 100, 90) with { NeutralSite = null }).ToJson();
        await db.SaveChangesAsync();
        _nba.Answer = _ => null;
        await Job(db).RunAsync();
        Assert.Equal(4, StoredGameFacts.Read(row, 100, 90).Home.Count);
        _nba.Answer = _ => Board(NbaCalendar.Today().AddDays(-1), Finished(25, 25, 25, 25));
        await Job(db).RunAsync();
        Assert.Equal(["scoreboardv3", "boxscoresummaryv3", "scoreboardv3", "scoreboardv3"], _nba.Calls);

        var detail = await Detail(site);
        Assert.Equal("[25,25,25,25]", detail.GetProperty("homePeriods").GetRawText());
        Assert.True(detail.GetProperty("neutralSite").GetBoolean());

        var stored = await db.SyncStates.SingleAsync(s => s.Key == StoredGameFacts.Key(Id));
        Assert.Empty(StoredGameFacts.Read(stored, game.HomeScore + 1, game.VisitorScore).Home);
        stored.Value = "not json";
        Assert.Same(StoredGameFacts.None, StoredGameFacts.Read(stored, game.HomeScore, game.VisitorScore));
    }

    [Fact]
    public async Task Job_RefusesQuartersForAnotherScoreAndStopsWhenTheFeedIsDown()
    {
        Site();
        using var scope = _host!.Services.CreateScope();
        var (db, game) = await Yesterday(scope);
        _nba.Answer = endpoint => endpoint == "scoreboardv3" ? null : new JsonObject { ["boxScoreSummary"] = Finished(25, 25, 25, 26) };
        await Job(db).RunAsync();
        var row = await db.SyncStates.SingleAsync(s => s.Key == StoredGameFacts.Key(Id));
        Assert.Empty(StoredGameFacts.Read(row, game.HomeScore, game.VisitorScore).Home);

        for (var i = 2; i < 12; i++)
            db.Games.Add(new Game { Id = $"00299000{i:00}", SeasonId = game.SeasonId, Status = "Final", HomeTeamId = Celtics, VisitorTeamId = Lakers, HomeScore = 100, VisitorScore = 90, Date = game.Date });
        await db.SaveChangesAsync();
        _nba.Calls.Clear();
        _nba.Answer = _ => throw new HttpRequestException("down");
        await Job(db).RunAsync();
        Assert.Equal(3, _nba.Calls.Count);
    }

    [Fact]
    public async Task FeedCheck_ShowsBothRepliesAndWhatWasRead()
    {
        _nba.Answer = endpoint => endpoint == "scoreboardv3" ? Board(Day, Third()) : new JsonObject { ["boxScoreSummary"] = Third() };
        var output = new StringWriter();
        Assert.Equal(0, await FeedCheck.Run(_nba, "2027-01-12", Id, output));
        Assert.Contains("PT07M38.00S", output.ToString());
        _nba.Answer = _ => null;
        Assert.Equal(2, await FeedCheck.Run(_nba, "2027-01-12", Id, output));
        Assert.Equal(64, await FeedCheck.Run(_nba, "yesterday", Id, output));
    }
}
