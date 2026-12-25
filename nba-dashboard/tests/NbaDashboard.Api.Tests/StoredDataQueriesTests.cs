using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using NbaDashboard.Api.Queries;
using NbaDashboard.Api.Tests.Fixtures;
using NbaDashboard.Api.Tests.Helpers;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Api.Tests;

/// <summary>Endpoints that answer from stored finals only. Every game here is invented.</summary>
public sealed class StoredDataQueriesTests : IDisposable
{
    private const int Celtics = TestDataSeeder.CelticsId;
    private const int Lakers = TestDataSeeder.LakersId;
    private const int Thunder = TestDataSeeder.ThunderId;
    private const int Tatum = 1628369;
    private const int Brown = 1627759;
    private const int James = 2544;

    private readonly TestWebApplicationFactory _factory = new();
    private readonly IServiceScope _scope;
    private readonly AppDbContext _db;
    private readonly Season _season;
    private readonly DateOnly _today = StoredGames.TodayEastern();
    private int _next = 1;

    public StoredDataQueriesTests()
    {
        _scope = _factory.Services.CreateScope();
        _db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _db.PlayerGameAdvanced.RemoveRange(_db.PlayerGameAdvanced);
        _db.PlayerGameStats.RemoveRange(_db.PlayerGameStats);
        _db.Games.RemoveRange(_db.Games);
        _db.SaveChanges();
        _season = _db.Seasons.Single();
        _season.Year = StoredGames.CurrentSeasonYear();
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _factory.Dispose();
    }

    private static DateTime Midnight(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private Game Final(DateOnly day, int home, int visitor, int homeScore, int visitorScore, string status = "Final")
    {
        var game = new Game
        {
            Id = $"00299{_next++:D5}", SeasonId = _season.Id, Date = Midnight(day), Status = status,
            HomeTeamId = home, VisitorTeamId = visitor, HomeScore = homeScore, VisitorScore = visitorScore,
            IngestedAt = Midnight(day).AddHours(27),
        };
        _db.Games.Add(game);
        return game;
    }

    private void Line(Game game, int player, int team, decimal minutes, int points = 0, int rebounds = 0, int assists = 0) =>
        _db.PlayerGameStats.Add(new PlayerGameStats
        {
            GameId = game.Id, PlayerId = player, TeamId = team, Minutes = minutes, Points = points, Rebounds = rebounds, Assists = assists,
        });

    private void Scoreboard(DateOnly day, params (string Id, int Home, int Visitor, string Status)[] games)
    {
        static JsonElement Cell(object value) => JsonSerializer.SerializeToElement(value);
        var payload = new ScoreboardV2Response
        {
            ResultSets =
            [
                new ScoreboardResultSet
                {
                    Name = "GameHeader",
                    Headers = ["GAME_ID", "GAME_STATUS_TEXT", "HOME_TEAM_ID", "VISITOR_TEAM_ID"],
                    RowSet = games.Select(g => new List<JsonElement> { Cell(g.Id), Cell(g.Status), Cell(g.Home), Cell(g.Visitor) }).ToList(),
                },
            ],
        };
        _db.CachedScoreboards.Add(new CachedScoreboard { Date = day, PayloadJson = JsonSerializer.Serialize(payload), FetchedAt = Midnight(day).AddHours(28) });
    }

    private async Task<JsonElement> Get(string path)
    {
        await _db.SaveChangesAsync();
        var response = await _factory.CreateClient().GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");
        Assert.Equal(0, _factory.FakeNbaClient.CallCount);
        return JsonDocument.Parse(body).RootElement;
    }

    private async Task<HttpStatusCode> Status(string path) => (await _factory.CreateClient().GetAsync(path)).StatusCode;

    // ─── Results ───

    [Fact]
    public async Task Results_EveryListedGameStored_IsComplete()
    {
        var day = _today.AddDays(-1);
        var game = Final(day, Celtics, Lakers, 120, 118);
        Line(game, Tatum, Celtics, 265m);
        Line(game, James, Lakers, 264.9m);
        Final(day.AddDays(-1), Celtics, Thunder, 90, 80);
        Final(day, Thunder, Lakers, 0, 0, "Scheduled");
        Scoreboard(day, (game.Id, Celtics, Lakers, "Final/OT"), ("0029999999", Thunder, Lakers, "PPD"));

        var slate = await Get($"/api/games/results?date={day:yyyy-MM-dd}");

        Assert.Equal("complete", slate.GetProperty("coverage").GetString());
        Assert.Equal(1, slate.GetProperty("expected").GetInt32());
        Assert.EndsWith("Z", slate.GetProperty("updatedAt").GetString());
        var row = Assert.Single(slate.GetProperty("games").EnumerateArray());
        Assert.Equal(game.Id, row.GetProperty("id").GetString());
        Assert.Equal($"{day:yyyy-MM-dd}", row.GetProperty("gameDate").GetString());
        Assert.Equal("Final", row.GetProperty("status").GetString());
        Assert.Equal(120, row.GetProperty("homeScore").GetInt32());
        Assert.Equal(118, row.GetProperty("visitorScore").GetInt32());
        Assert.Equal(1, row.GetProperty("overtimes").GetInt32());
    }

    [Fact]
    public async Task Results_ListedGameMissing_IsPartial()
    {
        var day = _today.AddDays(-1);
        var game = Final(day, Celtics, Lakers, 101, 99);
        Scoreboard(day, (game.Id, Celtics, Lakers, "Final"), ("0029999999", Thunder, Lakers, "Q3 4:10"));

        var slate = await Get($"/api/games/results?date={day:yyyy-MM-dd}");

        Assert.Equal("partial", slate.GetProperty("coverage").GetString());
        Assert.Equal(2, slate.GetProperty("expected").GetInt32());
        Assert.Equal(JsonValueKind.Null, slate.GetProperty("games")[0].GetProperty("overtimes").ValueKind);
    }

    [Fact]
    public async Task Results_LevelScoreIsNotAResultAndAnIncompleteListProvesNothing()
    {
        var failed = Final(_today.AddDays(-1), Celtics, Lakers, 0, 0);
        Scoreboard(_today.AddDays(-1), (failed.Id, Celtics, Lakers, "Final"));
        Final(_today.AddDays(-2), Celtics, Lakers, 100, 90);
        Scoreboard(_today.AddDays(-2));

        var level = await Get($"/api/games/results?date={_today.AddDays(-1):yyyy-MM-dd}");
        Assert.Equal("partial", level.GetProperty("coverage").GetString());
        Assert.Empty(level.GetProperty("games").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, await Status($"/api/games/{failed.Id}"));

        var unlisted = await Get($"/api/games/results?date={_today.AddDays(-2):yyyy-MM-dd}");
        Assert.Equal("unknown", unlisted.GetProperty("coverage").GetString());
        Assert.Equal(JsonValueKind.Null, unlisted.GetProperty("expected").ValueKind);
        Assert.Single(unlisted.GetProperty("games").EnumerateArray());
    }

    [Fact]
    public async Task Results_NoSavedList_IsUnknownNotEmptyDay()
    {
        var slate = await Get($"/api/games/results?date={_today.AddDays(-1):yyyy-MM-dd}");

        Assert.Equal("unknown", slate.GetProperty("coverage").GetString());
        Assert.Equal(JsonValueKind.Null, slate.GetProperty("expected").ValueKind);
        Assert.Equal(JsonValueKind.Null, slate.GetProperty("updatedAt").ValueKind);
        Assert.Empty(slate.GetProperty("games").EnumerateArray());
    }

    [Fact]
    public async Task Results_ListWithNoGames_IsACompleteEmptyDay()
    {
        Scoreboard(_today.AddDays(-1));

        var slate = await Get($"/api/games/results?date={_today.AddDays(-1):yyyy-MM-dd}");

        Assert.Equal("complete", slate.GetProperty("coverage").GetString());
        Assert.Equal(0, slate.GetProperty("expected").GetInt32());
    }

    [Fact]
    public void ListedGames_UnreadablePayload_IsNull()
    {
        const string headers = """["GAME_ID","GAME_STATUS_TEXT","HOME_TEAM_ID","VISITOR_TEAM_ID"]""";
        string[] payloads =
        [
            "{}",
            "not json",
            """{"ResultSets":[{"Name":"GameHeader","Headers":["GAME_ID"],"RowSet":[["1"]]}]}""",
            """{"ResultSets":[{"Name":"GameHeader","Headers":["GAME_ID","HOME_TEAM_ID","VISITOR_TEAM_ID"],"RowSet":[["1",1,2]]}]}""",
            """{"ResultSets":[{"Name":"GameHeader","Headers":["GAME_STATUS_TEXT","HOME_TEAM_ID","VISITOR_TEAM_ID"],"RowSet":[["Final",1,2]]}]}""",
            $$"""{"ResultSets":[{"Name":"GameHeader","Headers":{{headers}},"RowSet":[["1","Final",null,2]]}]}""",
            $$"""{"ResultSets":[{"Name":"GameHeader","Headers":{{headers}},"RowSet":[["1","Final"]]}]}""",
        ];
        Assert.All(payloads, payload => Assert.Null(StoredGames.ListedGames(new CachedScoreboard { PayloadJson = payload })));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?date=")]
    [InlineData("?date=12/20/2026")]
    [InlineData("?date=2026-02-30")]
    public async Task Results_BadDate_Is400(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, await Status($"/api/games/results{query}"));

    [Theory]
    [InlineData(240, 240, 0)]
    [InlineData(239.8, 240.1, 0)]
    [InlineData(290, 290, 2)]
    [InlineData(265, 240, null)]
    [InlineData(228, 228, null)]
    [InlineData(0, 0, null)]
    public void Overtimes_NeedsBothTeamsMinutesToAgree(double home, double visitor, int? expected) =>
        Assert.Equal(expected, StoredGames.Overtimes((decimal)home, (decimal)visitor));

    // ─── Recent games ───

    [Fact]
    public async Task Recent_ReturnsNewestFirstWithinTheLimitAndSeason()
    {
        var oldSeason = new Season { Id = 77, Year = _season.Year - 1 };
        _db.Seasons.Add(oldSeason);
        Final(_today.AddDays(-400), Celtics, Lakers, 1, 2).SeasonId = 77;
        var first = Final(_today.AddDays(-6), Celtics, Lakers, 100, 90);
        var second = Final(_today.AddDays(-4), Thunder, Celtics, 95, 105);
        var third = Final(_today.AddDays(-2), Celtics, Thunder, 80, 90);
        Final(_today.AddDays(-1), Thunder, Lakers, 80, 90);

        var two = await Get($"/api/teams/{Celtics}/recent?limit=2");
        var all = await Get($"/api/teams/{Celtics}/recent");

        Assert.Equal(_season.Year, two.GetProperty("seasonYear").GetInt32());
        Assert.Equal([third.Id, second.Id], two.GetProperty("games").EnumerateArray().Select(g => g.GetProperty("id").GetString()));
        Assert.Equal([third.Id, second.Id, first.Id], all.GetProperty("games").EnumerateArray().Select(g => g.GetProperty("id").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, await Status("/api/teams/5/recent"));
    }

    // ─── Team averages ───

    [Fact]
    public async Task Averages_CountOnlyThisRegularSeasonAndGamesWithPlayerRows()
    {
        var a = Final(_today.AddDays(-5), Celtics, Lakers, 110, 100);
        Line(a, Tatum, Celtics, 40m, rebounds: 30, assists: 20);
        Line(a, Brown, Celtics, 0m, rebounds: 11, assists: 5);
        Line(a, James, Lakers, 40m, rebounds: 99, assists: 99);
        var b = Final(_today.AddDays(-3), Lakers, Celtics, 120, 101);
        Line(b, Tatum, Celtics, 40m, rebounds: 40, assists: 26);
        Final(_today.AddDays(-1), Celtics, Thunder, 99, 98);
        Final(_today.AddDays(-1), Celtics, Thunder, 200, 10).Postseason = true;

        var rows = await Get($"/api/teams/season-averages?teamIds={Celtics},{Celtics},5");

        var row = Assert.Single(rows.EnumerateArray());
        Assert.Equal(Celtics, row.GetProperty("teamId").GetInt32());
        Assert.Equal(3, row.GetProperty("gamesPlayed").GetInt32());
        Assert.Equal(2, row.GetProperty("wins").GetInt32());
        Assert.Equal(1, row.GetProperty("losses").GetInt32());
        Assert.Equal(103.3m, row.GetProperty("points").GetDecimal());
        Assert.Equal(106.0m, row.GetProperty("allowed").GetDecimal());
        Assert.Equal(40.5m, row.GetProperty("rebounds").GetDecimal());
        Assert.Equal(25.5m, row.GetProperty("assists").GetDecimal());
        Assert.Equal(2, row.GetProperty("boxScoreGames").GetInt32());
        Assert.Equal($"{_today.AddDays(-1):yyyy-MM-dd}", row.GetProperty("lastPlayed").GetString());
    }

    [Fact]
    public async Task Averages_LastPlayedUsesListedGamesAndRefusesUnseenDays()
    {
        Final(_today.AddDays(-4), Celtics, Lakers, 110, 100);
        Final(_today.AddDays(-2), Thunder, Lakers, 110, 100);
        Scoreboard(_today.AddDays(-3), ("0029999998", Thunder, Celtics, "PPD"));
        Scoreboard(_today.AddDays(-2), ("0029999997", Thunder, Celtics, "Final"));
        Scoreboard(_today.AddDays(-1));

        var rows = (await Get($"/api/teams/season-averages?teamIds={Celtics},{Lakers}")).EnumerateArray().ToList();

        Assert.All(rows, row => Assert.Equal($"{_today.AddDays(-2):yyyy-MM-dd}", row.GetProperty("lastPlayed").GetString()));
        Assert.Equal(1, rows[0].GetProperty("gamesPlayed").GetInt32());
        Assert.Equal($"{_today.AddDays(-4):yyyy-MM-dd}", rows[0].GetProperty("through").GetString());
        var savedBeforeTip = new Dictionary<DateOnly, List<StoredGames.ListedGame>> { [_today.AddDays(-1)] = [new("1", Celtics, Lakers, false, false)] };
        Assert.Null(StoredGames.LastPlayed(Celtics, _today.AddDays(-2), _today, savedBeforeTip));
        Assert.Equal(_today.AddDays(-2), StoredGames.LastPlayed(Thunder, _today.AddDays(-2), _today, savedBeforeTip));
        Assert.Null(StoredGames.LastPlayed(Celtics, _today.AddDays(-2), _today, new Dictionary<DateOnly, List<StoredGames.ListedGame>>()));
    }

    [Fact]
    public async Task Averages_TeamWithoutGamesAndBadInput()
    {
        var row = Assert.Single((await Get($"/api/teams/season-averages?teamIds={Thunder}")).EnumerateArray());
        Assert.Equal(0, row.GetProperty("gamesPlayed").GetInt32());
        foreach (var unknown in new[] { "points", "allowed", "rebounds", "assists", "lastPlayed" })
            Assert.Equal(JsonValueKind.Null, row.GetProperty(unknown).ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, await Status("/api/teams/season-averages"));
        Assert.Equal(HttpStatusCode.BadRequest, await Status("/api/teams/season-averages?teamIds=1,x"));
    }

    [Fact]
    public async Task Averages_WithoutBoxScores_AreUnknownNotZero()
    {
        Final(_today.AddDays(-1), Celtics, Lakers, 110, 100);

        var row = Assert.Single((await Get($"/api/teams/season-averages?teamIds={Celtics}")).EnumerateArray());

        Assert.Equal(110m, row.GetProperty("points").GetDecimal());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("rebounds").ValueKind);
        Assert.Equal(JsonValueKind.Null, row.GetProperty("assists").ValueKind);
        Assert.Equal(0, row.GetProperty("boxScoreGames").GetInt32());
    }

    // ─── Player history ───

    [Fact]
    public async Task History_CountsScorelessGamesButNotGamesSatOut()
    {
        Line(Final(_today.AddDays(-5), Celtics, Lakers, 110, 100), Tatum, Celtics, 30m, 20);
        Line(Final(_today.AddDays(-4), Celtics, Lakers, 90, 100), Tatum, Celtics, 30m, 30);
        Line(Final(_today.AddDays(-3), Celtics, Lakers, 110, 100), Tatum, Celtics, 0m);
        var path = $"/api/players/history?playerId={Tatum}&fromSeason={_season.Year}";

        var satOut = await Get(path);
        Assert.Equal(2, satOut.GetProperty("metrics").GetProperty("totalGames").GetInt32());
        Assert.Equal(25.0, satOut.GetProperty("metrics").GetProperty("avgPoints").GetDouble());
        Assert.Equal(25.0, satOut.GetProperty("seasonStats")[0].GetProperty("points").GetDouble());
        Assert.Equal(2, satOut.GetProperty("gameLog").GetArrayLength());
        Assert.Equal([1, 1], satOut.GetProperty("winLossSplits").EnumerateArray().Select(s => s.GetProperty("gamesPlayed").GetInt32()));

        // Four seconds without a point is still a game played.
        Line(Final(_today.AddDays(-2), Celtics, Lakers, 110, 100), Tatum, Celtics, 4m / 60m);
        var brief = await Get($"{path}&toSeason={_season.Year + 1}");
        Assert.Equal(3, brief.GetProperty("metrics").GetProperty("totalGames").GetInt32());
        Assert.Equal(16.7, brief.GetProperty("metrics").GetProperty("avgPoints").GetDouble());

        var found = Assert.Single((await Get("/api/players/search?query=tatum")).EnumerateArray());
        Assert.Equal(3, found.GetProperty("gamesPlayed").GetInt32());
    }

    // ─── Finals without a real score ───

    [Fact]
    public async Task Matchup_PlaceholderScoresAreNotWins()
    {
        Final(_today.AddDays(-3), Celtics, Lakers, 110, 100);
        Final(_today.AddDays(-2), Celtics, Lakers, 0, 0);
        Final(_today.AddDays(-1), Celtics, Lakers, 0, 88);

        var matchup = await Get($"/api/teams/{Celtics}/matchup/{Lakers}");

        Assert.Single(matchup.GetProperty("games").EnumerateArray());
        Assert.Equal(1, matchup.GetProperty("teamWins").GetInt32());
        Assert.Equal(0, matchup.GetProperty("opponentWins").GetInt32());
    }

    [Fact]
    public async Task HotTeams_PlaceholderScoresAreNotLosses()
    {
        for (var i = 0; i < 10; i++)
            Final(_today.AddDays(i - 12), Celtics, Lakers, i >= 5 ? 120 : 100, i >= 5 ? 110 : 105);
        Final(_today.AddDays(-1), Celtics, Lakers, 0, 0);

        var result = await Get("/api/hot/teams?window=5");

        var celtics = result.GetProperty("hot").EnumerateArray().Concat(result.GetProperty("cold").EnumerateArray())
            .Single(t => t.GetProperty("team").GetProperty("id").GetInt32() == Celtics);
        Assert.Equal(5, celtics.GetProperty("windowWins").GetInt32());
        Assert.Equal(0, celtics.GetProperty("windowLosses").GetInt32());
        Assert.Equal(120m, celtics.GetProperty("windowPtsScored").GetDecimal());
    }

    [Fact]
    public async Task HotPlayers_MissingAdvancedRowsDoNotMakeAPlayerCold()
    {
        for (var i = 0; i < 10; i++)
        {
            var game = Final(_today.AddDays(i - 12), Celtics, Lakers, 110, 100);
            Line(game, Tatum, Celtics, 30m, i >= 5 ? 21 : 20);
            if (i < 5)
                _db.PlayerGameAdvanced.Add(new PlayerGameAdvanced { GameId = game.Id, PlayerId = Tatum, TeamId = Celtics, Minutes = 30m, TsPct = 0.6m, NetRating = 10m });
        }

        var result = await Get("/api/hot/players?window=5");

        Assert.Empty(result.GetProperty("cold").EnumerateArray());
        Assert.Equal(0.3m, Assert.Single(result.GetProperty("hot").EnumerateArray()).GetProperty("heatScore").GetDecimal());
    }

    // ─── Standings ───

    private void Snapshot(int team, int wins, int losses) => SnapshotOn(_today, team, wins, losses);

    private void SnapshotOn(DateOnly day, int team, int wins, int losses) => _db.StandingsSnapshots.Add(new StandingsSnapshot
    {
        TeamId = team, SeasonId = _season.Id, SnapshotDate = Midnight(day), Wins = wins, Losses = losses, ConfRank = 1,
    });

    [Fact]
    public async Task Standings_AddsFormOnlyWhereStoredFinalsMatchTheRecord()
    {
        // Celtics: W L W W W W L W, then a game on the snapshot date that the record cannot include.
        bool[] results = [true, false, true, true, true, true, false, true];
        for (var i = 0; i < results.Length; i++)
            Final(_today.AddDays(i - 9), i % 2 == 0 ? Celtics : Lakers, i % 2 == 0 ? Lakers : Celtics,
                results[i] == (i % 2 == 0) ? 110 : 100, results[i] == (i % 2 == 0) ? 100 : 110);
        Final(_today, Celtics, Thunder, 80, 100);
        Snapshot(Celtics, 6, 2);
        Snapshot(Lakers, 3, 6);
        Snapshot(Thunder, 0, 0);
        var label = $"{_season.Year}-{(_season.Year + 1) % 100:D2}";
        _db.SyncStates.Add(new SyncState { Key = $"standings_{label}_{_today:yyyy-MM-dd}", UpdatedAt = Midnight(_today).AddHours(5) });

        var rows = (await Get("/api/standings")).EnumerateArray().ToDictionary(r => r.GetProperty("team").GetProperty("id").GetInt32());

        Assert.Equal(["L", "W", "W", "W", "W", "L", "W"], rows[Celtics].GetProperty("lastSeven").EnumerateArray().Select(m => m.GetString()));
        Assert.Equal($"{_today.AddDays(-2):yyyy-MM-dd}", rows[Celtics].GetProperty("through").GetString());
        Assert.Equal($"{_today:yyyy-MM-dd}T05:00:00Z", rows[Celtics].GetProperty("updatedAt").GetString());
        Assert.False(rows[Lakers].TryGetProperty("lastSeven", out _));
        Assert.False(rows[Lakers].TryGetProperty("through", out _));
        Assert.False(rows[Thunder].TryGetProperty("lastSeven", out _));
    }

    [Fact]
    public async Task Standings_WithoutSyncTime_LeavesUpdatedAtOut()
    {
        Snapshot(Celtics, 1, 0);

        var row = Assert.Single((await Get("/api/standings")).EnumerateArray());

        Assert.False(row.TryGetProperty("updatedAt", out _));
        Assert.Equal(1, row.GetProperty("wins").GetInt32());
    }

    // ─── Game detail ───

    [Fact]
    public async Task Game_ReturnsBoxScoresShotsAndAveragesEnteringTheGame()
    {
        var before = Final(new DateOnly(_season.Year, 11, 1), Celtics, Lakers, 110, 100);
        Line(before, Tatum, Celtics, 40m, rebounds: 44, assists: 22);
        var game = Final(new DateOnly(_season.Year, 11, 4), Lakers, Celtics, 90, 95);
        Line(game, Brown, Celtics, 0m);
        Line(game, Tatum, Celtics, 240m, points: 95, rebounds: 9, assists: 9);
        Line(game, James, Lakers, 240m, points: 90);
        Final(new DateOnly(_season.Year, 11, 6), Celtics, Lakers, 150, 50);
        await _db.SaveChangesAsync();
        var line = _db.PlayerGameStats.Single(s => s.GameId == game.Id && s.PlayerId == Tatum);
        (line.FieldGoalsMade, line.FieldGoalsAttempted, line.ThreePointersMade, line.ThreePointersAttempted, line.FreeThrowsMade, line.FreeThrowsAttempted)
            = (30, 60, 10, 25, 25, 28);
        SnapshotOn(new DateOnly(_season.Year, 11, 7), Celtics, 3, 0);
        SnapshotOn(new DateOnly(_season.Year, 11, 7), Lakers, 0, 3);

        var detail = await Get($"/api/games/{game.Id}");

        Assert.Equal($"{_season.Year}-11-04", detail.GetProperty("gameDate").GetString());
        Assert.Equal("Final", detail.GetProperty("status").GetString());
        Assert.Equal(90, detail.GetProperty("homeScore").GetInt32());
        Assert.Equal(0, detail.GetProperty("overtimes").GetInt32());
        foreach (var unknown in new[] { "tipoff", "neutralSite", "period", "clock" })
            Assert.Equal(JsonValueKind.Null, detail.GetProperty(unknown).ValueKind);
        Assert.Equal(0, detail.GetProperty("homePeriods").GetArrayLength());
        Assert.Equal(1, detail.GetProperty("homePlayers").GetArrayLength());
        Assert.Equal([Tatum, Brown], detail.GetProperty("visitorPlayers").EnumerateArray().Select(p => p.GetProperty("playerId").GetInt32()));
        var tatum = detail.GetProperty("visitorPlayers")[0];
        Assert.Equal([30, 60, 10, 25, 25, 28], new[] { "fieldGoalsMade", "fieldGoalsAttempted", "threePointersMade", "threePointersAttempted", "freeThrowsMade", "freeThrowsAttempted" }
            .Select(key => tatum.GetProperty(key).GetInt32()));
        Assert.Equal([Lakers, Celtics], detail.GetProperty("pregame").EnumerateArray().Select(t => t.GetProperty("teamId").GetInt32()));
        var celtics = detail.GetProperty("pregame")[1];
        Assert.Equal(1, celtics.GetProperty("wins").GetInt32());
        Assert.Equal(110.0m, celtics.GetProperty("points").GetDecimal());
        Assert.Equal(44.0m, celtics.GetProperty("rebounds").GetDecimal());
        Assert.Equal($"{_season.Year}-11-01", celtics.GetProperty("lastPlayed").GetString());
    }

    [Fact]
    public async Task Game_PregameNeedsTheOfficialRecordAndHidesRestAroundTheCupFinal()
    {
        Final(new DateOnly(_season.Year, 12, 10), Celtics, Lakers, 110, 100);
        var game = Final(new DateOnly(_season.Year, 12, 19), Celtics, Lakers, 90, 95);
        SnapshotOn(new DateOnly(_season.Year, 12, 20), Celtics, 1, 1);
        SnapshotOn(new DateOnly(_season.Year, 12, 20), Lakers, 1, 1);
        await _db.SaveChangesAsync();

        var matched = await StoredGames.PregameAsync(_db, game, _season.Year, default);
        Assert.NotNull(matched);
        Assert.All(matched, team => Assert.Null(team.LastPlayed));

        _db.StandingsSnapshots.Single(s => s.TeamId == Lakers).Losses = 2;
        await _db.SaveChangesAsync();
        Assert.Null(await StoredGames.PregameAsync(_db, game, _season.Year, default));
    }

    [Fact]
    public async Task Game_WithoutAStoredFinal_Is404()
    {
        var game = Final(_today, Celtics, Lakers, 0, 0, "Scheduled");
        await _db.SaveChangesAsync();
        Assert.Equal(HttpStatusCode.NotFound, await Status($"/api/games/{game.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await Status("/api/games/0000000000"));
    }

    // ─── Scoring jumps ───

    [Fact]
    public async Task Scoring_ComparesPlayedGamesOnlyAndRanksExactly()
    {
        // Ten played games each. Tatum rises 10, Brown falls, James rises 0.2 after a move to Boston.
        for (var i = 0; i < 10; i++)
        {
            var recent = i >= 5;
            var game = Final(_today.AddDays(i - 12), Celtics, Lakers, 100, 90);
            Line(game, Tatum, Celtics, 30m, recent ? 30 : 20);
            Line(game, Brown, Celtics, i == 0 ? 0.5m : 30m, recent ? 10 : 20);
            Line(game, James, recent ? Celtics : Lakers, 30m, i == 9 ? 21 : 20);
            Line(game, 203076, Lakers, i == 0 ? 0m : 30m, recent ? 40 : 10);
        }
        var bench = Final(_today.AddDays(-1), Celtics, Lakers, 100, 90);
        Line(bench, Tatum, Celtics, 0m);

        var result = await Get("/api/hot/scoring?window=5");

        Assert.Equal(5, result.GetProperty("window").GetInt32());
        // Davis has nine played games, so he is not compared. Brown's 30 seconds count as a game.
        Assert.Equal(3, result.GetProperty("eligible").GetInt32());
        Assert.Equal($"{_today.AddDays(-3):yyyy-MM-dd}", result.GetProperty("through").GetString());
        var players = result.GetProperty("players").EnumerateArray().ToList();
        Assert.Equal([Tatum, James], players.Select(p => p.GetProperty("playerId").GetInt32()));
        Assert.Equal("Jayson Tatum", players[0].GetProperty("playerName").GetString());
        Assert.Equal(30.0m, players[0].GetProperty("ptsAvg").GetDecimal());
        Assert.Equal(20.0m, players[0].GetProperty("baselinePtsAvg").GetDecimal());
        Assert.Equal(10.0m, players[0].GetProperty("ptsDelta").GetDecimal());
        Assert.Equal(5, players[0].GetProperty("gamesPlayed").GetInt32());
        Assert.Equal(5, players[0].GetProperty("baselineGamesPlayed").GetInt32());
        Assert.Equal(Celtics, players[1].GetProperty("team").GetProperty("id").GetInt32());

        var ten = await Get("/api/hot/scoring?window=10");
        Assert.Equal(0, ten.GetProperty("eligible").GetInt32());
        Assert.Empty(ten.GetProperty("players").EnumerateArray());
    }

    [Fact]
    public async Task Scoring_RanksBeforeRounding()
    {
        // Rises of 1.143 and 1.086 both print as 1.1. Brown has more points and the lower id, so a
        // ranking of rounded numbers would put Brown first.
        for (var i = 0; i < 12; i++)
        {
            var game = Final(_today.AddDays(i - 14), Celtics, Lakers, 100, 90);
            Line(game, Tatum, Celtics, 30m, i >= 7 ? 20 : i == 0 ? 18 : 19);
            Line(game, Brown, Celtics, 30m, i == 11 ? 29 : i >= 7 ? 30 : i < 2 ? 28 : 29);
        }

        var players = (await Get("/api/hot/scoring?window=5")).GetProperty("players").EnumerateArray().ToList();

        Assert.Equal([Tatum, Brown], players.Select(p => p.GetProperty("playerId").GetInt32()));
        Assert.All(players, p => Assert.Equal(1.1m, p.GetProperty("ptsDelta").GetDecimal()));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("season")]
    public async Task Scoring_UnsupportedWindow_Is400(string window) =>
        Assert.Equal(HttpStatusCode.BadRequest, await Status($"/api/hot/scoring?window={window}"));
}
