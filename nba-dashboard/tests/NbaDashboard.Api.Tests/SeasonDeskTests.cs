using System.Globalization;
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

public class SeasonDeskTests : IAsyncLifetime
{
    private static readonly DateOnly Night = SeasonStoriesTests.Night;
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseSqlite("Data Source=:memory:").Options);
    private readonly List<PlayerLine> log;
    private readonly List<Game> games;

    public SeasonDeskTests() => (log, games) = SeasonStoriesTests.Season();

    public async Task InitializeAsync()
    {
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        var season = new Season { Year = 2023 };
        foreach (var id in new[] { 1, 2, 3, 4 })
            db.Teams.Add(new() { Id = id, Name = $"Team {id}", City = "Example", Abbreviation = $"T{id}", Conference = "", Division = "" });
        foreach (var id in games.SelectMany(g => g.PlayerGameStats).Select(p => p.PlayerId).Distinct())
            db.Players.Add(new() { Id = id, FirstName = "Player", LastName = $"{id}", TeamId = id > 100 ? id / 100 : id });
        foreach (var game in games)
        {
            game.Season = season;
            foreach (var row in game.PlayerGameStats)
                game.PlayerGameAdvanced.Add(new() { GameId = game.Id, PlayerId = row.PlayerId, TeamId = row.TeamId });
        }
        db.Games.AddRange(games);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    public async Task DisposeAsync()
    {
        await db.DisposeAsync();
        dir.Delete(true);
    }

    private FinalScore[] Scores => games.Where(g => DateOnly.FromDateTime(g.Date) == Night)
        .Select(g => new FinalScore(g.Id, g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore)).ToArray();

    [Fact]
    public async Task ReplayPrintsALabeledPaperWithSlumpsAndStreaks()
    {
        var page = JsonSerializer.SerializeToElement(await SeasonDesk.Replay(db, log, Night.AddDays(1), EditionSource.Fictional, dir.FullName), EditionStore.Json);
        if (Environment.GetEnvironmentVariable("SEASON_REPLAY_OUTPUT") is { Length: > 0 } path)
            await File.WriteAllTextAsync(path, page.GetRawText());
        Assert.True(page.GetProperty("reconstructed").GetBoolean());
        Assert.Equal("2023-12-10", page.GetProperty("edition").GetString());
        Assert.Equal("2023-12-09", page.GetProperty("gameDate").GetString());
        // These rows are made up, and the file has to say so.
        Assert.Equal("fictional", page.GetProperty("source").GetString());
        var stories = page.GetProperty("stories").EnumerateArray().ToArray();
        Assert.Equal(3, stories.Length);
        string[] Text(string name) => stories.Select(s => s.GetProperty(name).GetString()!).ToArray();
        int At(string headline) => Array.IndexOf(Text("headline"), headline) is >= 0 and var i ? i : throw new Xunit.Sdk.XunitException(headline);
        var (high, slump, run) = (At("Player 1 scored 60, topping a personal season high of 39"),
            At("Player 4 scored 2 after averaging 30.0 over 8 games"), At("Player 3 scored at least 39 in 3 straight games played"));
        // The chart shows the same games the claim was proven on.
        Assert.Equal(0, high);
        Assert.Equal(new[] { 17, 0, 4, 5, 4, 6, 6, 39, 60 },
            stories[0].GetProperty("art").GetProperty("scores").EnumerateArray().Select(s => s.GetInt32()));
        Assert.Equal(new[] { "breakout", "drop", "run" }, new[] { high, slump, run }.Select(i => stories[i].GetProperty("art").GetProperty("graphic").GetString()));
        Assert.Equal("Player 1", Text("playerName")[0]);
        Assert.Equal(1, stories[0].GetProperty("teamId").GetInt32());
        Assert.All(Text("resultText"), r => Assert.Matches(@"^T\d \d+ · T\d \d+$", r));
        Assert.All(Text("place"), p => Assert.Equal("Example", p));
        // Team 1 and Team 2 share a city, so the text needs their full names.
        Assert.Equal("Example Team 1 beat Example Team 2 121–112. In the previous 8 regular-season appearances, Player 1 topped out at 39 points.", Text("deck")[0]);
        Assert.Equal("Player 1 averaged 10.1 points per game across those 8 appearances. The rest of the team combined for 61 points against Example Team 2.",
            Assert.Single(stories[0].GetProperty("body").EnumerateArray()).GetString());
        string[][] Rows(int i) => stories[i].GetProperty("evidence").GetProperty("rows").EnumerateArray()
            .Select(r => r.EnumerateArray().Select(c => c.ToString()).ToArray()).ToArray();
        Assert.Equal(new[] { "Dec 9", "T2", "60", "W 121–112" }, Rows(high)[0]);
        Assert.Equal(new[] { "60", "39", "17", "6", "6" }, Rows(high).Select(r => r[2]));
        Assert.Equal(new[] { "2", "30", "30", "30", "30", "30" }, Rows(slump).Select(r => r[2]));
        Assert.Equal("at T3", Rows(slump)[0][1]);
        Assert.Equal(new[] { "39", "41", "40" }, Rows(run).Select(r => r[2]));
        Assert.Equal(new[] { stories[run].GetProperty("id").GetString() },
            stories[slump].GetProperty("related").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task ReplayRefusesSeasonsWithRenamedTeams() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => SeasonDesk.Replay(db, log, new(2008, 1, 2), EditionSource.Nba, dir.FullName));

    private Task<Shortlist> Run(ListClient nba, EditionStore store, DateOnly today, int hour = 7) =>
        DeskCommand.Morning(nba, db, store, today, new(hour, 30, 0), dir.FullName);

    [Fact]
    public async Task AQuietDayNeedsTheLeagueScheduleAndAnEmptyDatabase()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var (off, today) = (Night.AddDays(1), Night.AddDays(2));
        DateOnly[] around = [Night, Night.AddDays(3)];
        Assert.Equal("confirmedEmpty", (await Run(new(http, log) { Schedule = around }, store, today)).Schedule);
        // The schedule is down, has not started, belongs to another season, or lists a game that night,
        // such as a playoff game the season log would never show.
        foreach (var nba in new ListClient[] { new(http, log), new(http, log) { Schedule = [Night.AddDays(3)] },
            new(http, log) { Schedule = around, SeasonYear = "2022-23" }, new(http, log) { Schedule = [Night, off] },
            // It stops before this date, and its last game is not from the Finals.
            new(http, log) { Schedule = [Night] }, new(http, log) { Schedule = [Night], LastGame = "0042300311" } })
        {
            foreach (var hour in new[] { 6, 8 }) Assert.Equal("unconfirmed", (await Run(nba, store, today, hour)).Schedule);
        }
        // Games are stored for a date the scoreboard shows as empty.
        Assert.Equal("unconfirmed", (await Run(new(http, log) { Schedule = [Night.AddDays(-1), today] }, store, off)).Schedule);
        // After the Finals the list has nothing later to show.
        Assert.Equal("confirmedEmpty", (await Run(new(http, log) { Schedule = [Night], LastGame = "0042300405" }, store, today)).Schedule);
        // A failed scoreboard is never a quiet day.
        Assert.Equal("unconfirmed", (await Run(new(http, log) { Down = true, Schedule = around }, store, today, 8)).Schedule);
    }

    // The older scoreboard answers a day without games with an error.
    [Fact]
    public async Task TheNewerScoreboardStepsInWhenTheOlderOneFails()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var (today, off) = (Night.AddDays(1), Night.AddDays(2));
        DateOnly[] around = [Night, Night.AddDays(3)];
        var usual = await Run(new(http, log) { Board = Scores, Extra = ["PPD"] }, store, today);
        var list = await Run(new(http, log) { Board = Scores, Extra = ["PPD"], OlderDown = true }, store, today);
        Assert.NotEmpty(list.Stories);
        Assert.NotNull(list.Note);
        Assert.Equal(JsonSerializer.Serialize(usual), JsonSerializer.Serialize(list));
        // The older one can also get stuck on the pregame list.
        list = await Run(new(http, log) { Board = Scores, Extra = ["PPD"], OlderStale = true }, store, today);
        Assert.Equal(JsonSerializer.Serialize(usual), JsonSerializer.Serialize(list));
        // Or keep showing a postponed game as about to start.
        list = await Run(new(http, log) { Board = Scores, Extra = ["7:00 pm ET"], NewerExtra = ["PPD"] }, store, today);
        Assert.Equal(JsonSerializer.Serialize(usual), JsonSerializer.Serialize(list));
        // Or answer with another night's games.
        list = await Run(new(http, log) { Board = Scores, OlderDate = Night.AddDays(-1) }, store, today);
        Assert.Equal(usual.Stories.Length, list.Stories.Length);
        // It may not replace nine known finals with a shorter or emptier list.
        list = await Run(new(http, log) { Board = Scores, Extra = ["Halftime"], NewerGames = [] }, store, today, 8);
        Assert.Equal(Scores.Length, list.Finals!.Length);
        // An empty list on a night with games gets a second opinion too.
        list = await Run(new(http, log) { NewerGames = Scores }, store, today);
        Assert.Equal(usual.Stories.Length, list.Stories.Length);
        // When both agree that a game is unfinished, or the newer one has no answer, the night waits.
        list = await Run(new(http, log) { Board = Scores, Extra = ["Halftime"] }, store, today, 8);
        Assert.Empty(list.Stories);
        Assert.Equal(JsonSerializer.Serialize(list), JsonSerializer.Serialize(
            await Run(new(http, log) { Board = Scores, Extra = ["Halftime"], NewerDate = Night.AddDays(-1) }, store, today, 8)));
        Assert.Equal("unconfirmed", (await Run(new(http, log) { Board = Scores, OlderDown = true, NewerDate = Night.AddDays(-1) }, store, today, 8)).Schedule);

        Assert.Equal("confirmedEmpty", (await Run(new(http, log) { OlderDown = true, Schedule = around }, store, off)).Schedule);
        // It still takes the league schedule to call a day quiet, and an answer about the right date.
        Assert.Equal("unconfirmed", (await Run(new(http, log) { OlderDown = true }, store, off, 8)).Schedule);
        Assert.Equal("unconfirmed", (await Run(new(http, log) { OlderDown = true, Schedule = around, NewerDate = Night }, store, off, 8)).Schedule);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFailedOrEmptyScoreboardLeavesTheEditorsDraftAlone(bool down)
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        var early = today.ToDateTime(new(6, 30));
        var draft = store.Tick(early, await Run(new(http, log) { Board = Scores }, store, today));
        draft = store.Choose(early, draft.Version, "B");
        store.SetTagline(early, draft.Version, draft.Revision, "Still mine.");
        var broken = new ListClient(http, log) { Down = down };
        await Assert.ThrowsAnyAsync<Exception>(() => Run(broken, store, today));
        Assert.Equal(("B", "Still mine."), (store.Read(today)!.Decision, store.Read(today)!.Tagline));
        Assert.Equal("published", store.Tick(today.ToDateTime(new(8, 30)), await Run(broken, store, today, 8)).Status);
        var lead = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir.FullName, "public", "2023-12-10.json"))).RootElement.GetProperty("stories")[0];
        Assert.Equal((draft.Lead!.Headline, "Still mine."), (lead.GetProperty("headline").GetString(), lead.GetProperty("deck").GetString()));
        Assert.True(lead.GetProperty("evidence").GetProperty("rows").GetArrayLength() > 0);
    }

    [Fact]
    public async Task APostponedGameDoesNotCostTheNightItsStories()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        var full = await Run(new(http, log) { Board = Scores }, store, today);
        var list = await Run(new(http, log) { Board = Scores, Extra = ["PPD"] }, store, today);
        Assert.Null(full.Note);
        Assert.Equal("Team 2 at Team 1 was postponed and isn’t part of this edition.", list.Note);
        Assert.Equal(JsonSerializer.Serialize(full.Stories), JsonSerializer.Serialize(list.Stories));
        Assert.Equal("published", store.Tick(today.ToDateTime(new(7, 0)), list).Status);
        var page = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir.FullName, "public", "2023-12-10.json"))).RootElement;
        Assert.Equal(("complete", list.Note, 2), (page.GetProperty("status").GetString(), page.GetProperty("note").GetString(),
            page.GetProperty("finals").GetArrayLength()));
        Assert.Equal("Team 2 at Team 1 and Team 2 at Team 1 were called off and aren’t part of this edition.",
            (await Run(new(http, log) { Board = Scores, Extra = ["Postponed", "Canceled"] }, store, today)).Note);
    }

    [Theory]
    [InlineData("Halftime")]
    [InlineData("7:30 pm ET")]
    [InlineData("")]
    public async Task AGameUnfinishedForAnyOtherReasonLimitsTheEdition(string status)
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var nba = new ListClient(http, log) { Board = Scores, Extra = ["PPD", status] };
        var list = await Run(nba, store, Night.AddDays(1), 8);
        // The postponed game is explained by the note and is not one of the three.
        Assert.Equal(("played", "One of 3 games had no final score by the morning cutoff, so this edition carries verified finals only.", 2),
            (list.Schedule, list.Reason, list.Finals!.Length));
        Assert.NotNull(list.Note);
        Assert.Empty(list.Stories);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnUnfinishedNightCanBeHeldEarlyAndIsRememberedAtTheLastCall(bool hold)
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        DateTime At(int hour) => today.ToDateTime(new(hour, 30));
        // The first request fails, the next ones list an unfinished game, and the last one fails.
        var draft = store.Tick(At(6), await Run(new(http, log) { Down = true }, store, today, 6));
        Assert.Equal("unconfirmed", draft.List.Schedule);
        if (hold) store.Choose(At(6), draft.Version, "hold");
        draft = store.Tick(At(7), await Run(new(http, log) { Board = Scores, Extra = ["Halftime"] }, store, today));
        Assert.Equal((hold ? "held" : "waiting", "played"), (draft.Status, draft.List.Schedule));
        var last = store.Tick(At(8), await Run(new(http, log) { Down = true }, store, today, 8));
        Assert.Equal((hold ? "held" : "published", 2), (last.Status, last.List.Finals!.Length));
        Assert.StartsWith("One of 3 games had no final score", last.List.Reason);
    }

    [Fact]
    public async Task TheLastCallDropsADraftThatTheScoreboardOrDatabaseContradicts()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        var early = today.ToDateTime(new(6, 30));
        // Games are stored for this date, so a quiet draft from before the sync cannot run.
        store.Tick(early, Shortlist.Quiet(today));
        Assert.Equal("unconfirmed", (await Run(new(http, log) { Down = true }, store, today, 8)).Schedule);
        // A full slate, and then an unfinished game appears. The draft waits, and the last call decides.
        store.Tick(early, await Run(new(http, log) { Board = Scores }, store, today));
        var late = new ListClient(http, log) { Board = Scores, Extra = ["Halftime"] };
        await Assert.ThrowsAsync<InvalidDataException>(() => Run(late, store, today));
        Assert.Empty((await Run(late, store, today, 8)).Stories);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task ACorrectedScoreNeverRunsFromAnOldDraft(bool down, bool scoreToo)
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        var draft = store.Tick(today.ToDateTime(new(6, 30)), await Run(new(http, log) { Board = Scores }, store, today, 6));
        Assert.Contains("scored 60", draft.Lead!.Headline);
        var row = await db.PlayerGameStats.Include(p => p.Game).SingleAsync(p => p.GameId == draft.Lead.GameId && p.Points == 60);
        row.Points = 59;
        if (!scoreToo) (await db.PlayerGameStats.FirstAsync(p => p.GameId == row.GameId && p.TeamId == row.TeamId && p.PlayerId != row.PlayerId)).Points++;
        else if (row.TeamId == row.Game.HomeTeamId) row.Game.HomeScore--;
        else row.Game.VisitorScore--;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var last = store.Tick(today.ToDateTime(new(8, 30)), await Run(new(http, log) { Down = down }, store, today, 8));
        Assert.Equal("published", last.Status);
        Assert.Empty(last.List.Stories);
        Assert.StartsWith("Some stored results changed", last.List.Reason);
        // A final that changed is dropped too. One that did not still prints.
        Assert.Equal(draft.List.Finals!.Length - (scoreToo ? 1 : 0), last.List.Finals!.Length);
        Assert.DoesNotContain("scored 60", File.ReadAllText(Path.Combine(dir.FullName, "public", "2023-12-10.json")));
    }

    [Fact]
    public async Task ALimitedDraftDropsAFinalThatChanged()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        store.Tick(today.ToDateTime(new(6, 30)), await Run(new(http, log) { Board = Scores, Extra = ["Halftime"] }, store, today, 6));
        var id = Scores[0].Id;
        (await db.Games.SingleAsync(g => g.Id == id)).HomeScore += 2;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var list = await Run(new(http, log) { Down = true }, store, today, 8);
        Assert.StartsWith("Some stored results changed", list.Reason);
        Assert.Single(list.Finals!);
    }

    [Fact]
    public async Task AFinishedGameWithoutAScoreCountsAsOneWithoutAFinal()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var list = await Run(new(http, log) { Board = Scores, NoScore = Scores[0].Id }, store, Night.AddDays(1), 8);
        Assert.StartsWith("One of 2 games had no final score", list.Reason);
        Assert.Single(list.Finals!);
    }

    [Fact]
    public async Task AnEditionSaysWhenSeasonStoriesCouldNotBeChecked()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        // Share out each star's points, so no single-game rule applies either.
        foreach (var id in Scores.Select(x => x.Id).ToArray())
            foreach (var team in (await db.PlayerGameStats.Where(p => p.GameId == id).ToListAsync()).GroupBy(p => p.TeamId))
            {
                var rows = team.OrderByDescending(p => p.Points).ToArray();
                var moved = rows[0].Points / 2;
                rows[0].Points -= moved;
                rows[^1].Points += moved;
            }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var list = await Run(new(http, []) { Board = Scores }, store, Night.AddDays(1), 8);
        Assert.Equal((0, null, "Season highs, slumps and streaks couldn’t be checked for this edition."),
            (list.Stories.Length, list.Reason, list.Note));
    }

    [Fact]
    public void TheLeagueScheduleReadsFromJson()
    {
        var schedule = JsonSerializer.Deserialize<ScheduleLeagueV2Response>(
            """{"leagueSchedule":{"seasonYear":"2023-24","gameDates":[{"gameDate":"12/09/2023 00:00:00","games":[{"gameId":"0062300001"}]}]}}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!.LeagueSchedule!;
        Assert.Equal(("2023-24", "12/09/2023 00:00:00", "0062300001"),
            (schedule.SeasonYear, schedule.GameDates[0].GameDate, schedule.GameDates[0].Games[0].GameId));
    }

    [Fact]
    public async Task ANightCalledOffEntirelyIsNotAQuietDay()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var list = await Run(new(http, log) { Extra = ["PPD"], Schedule = [Night, Night.AddDays(3)] }, store, Night.AddDays(2));
        Assert.Equal(("played", "Every game on the schedule was called off, so there are no results."), (list.Schedule, list.Reason));
        Assert.Equal("limited", EditionStore.Public(new(list, "A", "auto", "waiting"), EditionSource.Nba).Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StoredFinalsRuleOutAnEditionWithNoResults(bool syncedLater)
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var today = Night.AddDays(1);
        var nba = new ListClient(http, log) { Extra = ["PPD"], ExtraId = Scores[0].Id };
        if (syncedLater)
        {
            // The draft was saved before the games were stored, and the last request fails.
            store.Tick(today.ToDateTime(new(6, 30)), MorningPaper.AllCalledOff(today, false));
            nba.Down = true;
        }
        var list = store.Tick(today.ToDateTime(new(8, 30)), await Run(nba, store, today, 8)).List;
        Assert.Equal(("played", "The list of games didn’t pass our checks by the morning cutoff, so this edition has no verified finals.", null),
            (list.Schedule, list.Reason, list.Note));
    }

    [Fact]
    public async Task AGameBothPostponedAndStoredBlocksTheStories()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var list = await Run(new(http, log) { Board = Scores[1..], Extra = ["PPD"], ExtraId = Scores[0].Id }, store, Night.AddDays(1));
        Assert.Empty(list.Stories);
        Assert.Contains("didn’t pass our checks", list.Reason);
        Assert.Null(list.Note);
    }

    [Fact]
    public async Task ABlockedDraftFromAnEarlierReleaseNeverRunsAsComplete()
    {
        using var http = new HttpClient();
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        File.WriteAllText(Path.Combine(dir.FullName, "2023-12-10.json"),
            """{"list":{"edition":"2023-12-10","blocker":"Check player coverage.","stories":[]},"version":"A","decision":"auto","status":"waiting"}""");
        Assert.Equal("unconfirmed", (await Run(new(http, log) { Down = true }, store, Night.AddDays(1), 8)).Schedule);
    }

    [Fact]
    public async Task ReplayRefusesASlateThatDiffersFromTheLog()
    {
        var edition = Night.AddDays(1);
        var last = games[^1].Id;
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            SeasonDesk.Replay(db, log.Where(l => l.GameId != last).ToArray(), edition, EditionSource.Fictional, dir.FullName));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            SeasonDesk.Replay(db, log.Where(l => l.GameId != last || l.PlayerId != 3).ToArray(), edition, EditionSource.Fictional, dir.FullName));
    }

    [Fact]
    public async Task ALaterTimeoutKeepsTheMorningsRanking()
    {
        using var http = new HttpClient();
        var nba = new ListClient(http, log);
        var first = await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName);
        Assert.NotNull(first!.Lead);
        nba.Down = true;
        var again = await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName);
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(again));
        Assert.Equal(1, nba.Calls);
    }

    [Fact]
    public async Task ATimeoutLeavesTheSingleGameRules()
    {
        using var http = new HttpClient();
        Assert.Null(await SeasonDesk.Latest(new ListClient(http, log) { Down = true }, db, Night, Scores, dir.FullName));
        // One of last night's games is not posted yet.
        Assert.Null(await SeasonDesk.Latest(new ListClient(http, log.Where(l => l.GameId != games[^1].Id)), db, Night, Scores, dir.FullName));
        Assert.Empty(dir.GetFiles());
    }

    [Fact]
    public async Task SeasonStoriesArrivingLateDoNotHoldAnEditorsChoice()
    {
        var edition = Night.AddDays(1);
        var early = edition.ToDateTime(new TimeOnly(6, 30));
        var slate = await SeasonDesk.Slate(db, Night);
        var plain = MorningPaper.Select(edition, Scores, slate);
        var ranked = MorningPaper.Select(edition, Scores, slate, SeasonStories.Select(Night, log, games));
        Assert.NotEqual(plain.Stories, ranked.Stories);

        var store = new EditionStore(dir.FullName, EditionSource.Fictional);
        var draft = store.Tick(early, EditionStore.KeepChoice(null, plain, plain));
        // Nobody has chosen yet, so the better list wins.
        Assert.Same(ranked, EditionStore.KeepChoice(draft, ranked, plain));
        store.Choose(early, draft.Version, "A");
        var done = store.Tick(early.AddMinutes(30), EditionStore.KeepChoice(store.Read(edition), ranked, plain));
        Assert.Equal("published", done.Status);
        Assert.Equal(plain.Stories[0].Headline, done.Lead!.Headline);
    }

    [Fact]
    public async Task AStoredChangeIsCheckedAgainstTheKeptLog()
    {
        using var http = new HttpClient();
        var nba = new ListClient(http, log);
        Assert.Equal(1, (await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName))!.Lead!.Featured.PlayerId);
        (await db.PlayerGameStats.FirstAsync(p => p.PlayerId == 1)).Points++;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var next = await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName);
        Assert.DoesNotContain(next!.Briefs.Append(next.Lead), s => s?.Featured.PlayerId == 1);
    }

    [Fact]
    public async Task PointsTheLogDisputesNeverReachAnyStory()
    {
        // The box says 61 and a teammate one fewer, so the team score still agrees with the scoreboard.
        var rows = await db.PlayerGameStats.Where(p => p.Game.Date == Night.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc) && p.TeamId == 1).ToListAsync();
        rows.Single(p => p.PlayerId == 1).Points++;
        rows.First(p => p.PlayerId != 1 && p.Points > 0).Points--;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        using var http = new HttpClient();
        var season = await SeasonDesk.Latest(new ListClient(http, log), db, Night, Scores, dir.FullName);
        var slate = await SeasonDesk.Slate(db, Night);
        Assert.Contains(MorningPaper.Select(Night.AddDays(1), Scores, slate).Stories, s => s.PlayerId == 1);
        foreach (var checks in new[] { season!, season!.WithoutStories() })
        {
            var list = MorningPaper.Select(Night.AddDays(1), Scores, slate, checks);
            var stories = list.Stories.Concat(list.Teams!).ToArray();
            Assert.DoesNotContain(stories, s => s.PlayerId == 1 || s.Headline.Contains("61"));
            // Neither team's article nor its table may repeat the number.
            Assert.DoesNotContain(stories, s => JsonSerializer.Serialize(s.Article).Contains("61"));
            Assert.Null(list.Teams!.Single(s => s.TeamId == 1).PlayerId);
            Assert.NotNull(list.Teams!.Single(s => s.TeamId == 3).PlayerId);
        }
    }

    [Fact]
    public async Task ACorrectedPointTotalIsToldOnceTheLogAgrees()
    {
        using var http = new HttpClient();
        var nba = new ListClient(http, log);
        Assert.NotNull(await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName));
        var line = log.FindIndex(l => l.Date == Night && l.PlayerId == 1);
        var other = log.FindIndex(l => l.Date == Night && l.TeamId == 1 && l.PlayerId != 1 && l.Points > 0);
        foreach (var (at, change) in new[] { (line, -1), (other, 1) })
        {
            var row = await db.PlayerGameStats.SingleAsync(p => p.GameId == log[at].GameId && p.PlayerId == log[at].PlayerId);
            row.Points += change;
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        // The NBA's own log still has the old number, and then it can't be reached.
        Assert.NotEmpty((await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName))!.Disputed);
        nba.Down = true;
        Assert.NotEmpty((await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName))!.Disputed);
        nba.Down = false;
        foreach (var (at, change) in new[] { (line, -1), (other, 1) }) log[at] = log[at] with { Points = log[at].Points + change };
        var calls = nba.Calls;
        Assert.NotEmpty((await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName, savedOnly: true))!.Disputed);
        Assert.Equal(calls, nba.Calls);
        Assert.Empty((await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName))!.Disputed);
        nba.Down = true;
        Assert.Empty((await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName))!.Disputed);
    }

    [Fact]
    public async Task LateEvidenceKeepsWhatTheEditorWrote()
    {
        var edition = Night.AddDays(1);
        var early = edition.ToDateTime(new TimeOnly(6, 30));
        var slate = await SeasonDesk.Slate(db, Night);
        var plain = MorningPaper.Select(edition, Scores, slate);
        var ranked = MorningPaper.Select(edition, Scores, slate, SeasonStories.Select(Night, log, games));
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var draft = store.Tick(early, plain with { Note = "One game was postponed." });
        // Only the words change here. The lead is still the automatic one.
        draft = store.Write(early, draft.Version, draft.Revision, draft.Lead!.Key, "headline", "A night to keep");
        Assert.Equal("auto", draft.Decision);
        var next = EditionStore.KeepChoice(store.Read(edition), ranked, plain);
        Assert.Same(plain, next);
        // The same holds for any list the draft could have been made from, in any place.
        Assert.Same(plain, EditionStore.KeepChoice(store.Read(edition), ranked, ranked with { Stories = [.. ranked.Stories.Take(1)] }, plain));
        next = next with { Note = draft.List.Note, Stories = [.. next.Stories.Select(s => s with { LastTime = "The last was in 2020." })] };
        var done = store.Tick(early.AddMinutes(30), next);
        Assert.Equal("published", done.Status);
        Assert.Equal("A night to keep", store.Release(edition)!.Stories[0].Headline);
        Assert.Equal("The last was in 2020.", store.Release(edition)!.Stories[0].LastTime);
    }

    [Fact]
    public void ParsesOnlyRegularSeasonGamesThroughTheDate()
    {
        var response = ListClient.Response([.. log, new("0042300001", Night, 1, 1, 100)]);
        Assert.Equal(log.Count(l => l.Date < Night), SeasonDesk.Parse(response, Night.AddDays(-1)).Count);
        Assert.Equal(log, SeasonDesk.Parse(response, Night));
        response.ResultSets[0].RowSet[0][4] = JsonSerializer.SerializeToElement<int?>(null);
        Assert.Throws<InvalidDataException>(() => SeasonDesk.Parse(response, Night));
        // Last night is not in the log yet.
        Assert.Throws<InvalidDataException>(() => SeasonDesk.Parse(ListClient.Response(log), Night.AddDays(1)));
    }

    [Fact]
    public void TheSeasonLogKeepsTheWholeLineWhenTheProviderSendsIt()
    {
        static LeagueGameFinderResponse Answer(params string[] leftOut)
        {
            (string Name, object Value)[] cells = [("PTS", 30), ("GAME_ID", "0022300001"), ("GAME_DATE", "2023-12-09"), ("TEAM_ID", 1), ("PLAYER_ID", 2), ("REB", 4), ("AST", 5),
                ("PLUS_MINUS", -6), ("FTM", 7), ("FG3M", 3), ("FGA", 20), ("FGM", 10), ("BLK", 1), ("STL", 9)];
            var sent = cells.Where(c => !leftOut.Contains(c.Name)).ToArray();
            return new() { ResultSets = [new GameFinderResultSet { Headers = sent.Select(c => c.Name).ToList(),
                RowSet = [sent.Select(c => JsonSerializer.SerializeToElement(c.Value)).ToList()] }] };
        }
        Assert.Equal(new BoxDetail(9, 1, 10, 20, 3, 7, -6), Assert.Single(SeasonDesk.Parse(Answer(), Night)).Detail);
        // Part of a line proves nothing, and the points still count.
        var part = Assert.Single(SeasonDesk.Parse(Answer("STL"), Night));
        Assert.Equal((null, 30, 4), (part.Detail, part.Points, part.Rebounds));
    }

    [Fact]
    public async Task AStoryBelowTheLeadScoreLeadsOnlyWhenNothingElseCan()
    {
        var slate = await SeasonDesk.Slate(db, Night);
        var scores = slate.Select(g => new FinalScore(g.Id, g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore)).ToArray();
        var edition = Night.AddDays(1);
        // Player 3's 39 after a steady run of 29s is worth a brief and not a lead.
        var game = slate.Single(g => g.HomeTeamId == 3);
        PlayerLine Row(string id, DateOnly day, int points) => new(id, day, 3, 3, points);
        var window = ScoringWindow.Measure(Enumerable.Range(0, 5).Select(i => Row($"{i}", Night.AddDays(i - 5), 29))
            .Append(Row(game.Id, Night, 39)), game.Id)!;
        var brief = SeasonPicks.From([new(SeasonAngle.High, window, new(game.HomeScore, 4, game.VisitorScore), null, null, [])]);
        Assert.Null(brief.Lead);
        Assert.Single(brief.Briefs);

        var paper = MorningPaper.Select(edition, scores, slate, brief);
        Assert.Equal(new[] { "Player 1 scored 60", "Player 2 scored 50", "Player 3 scored 39, topping a personal season high of 29" },
            paper.Stories.Take(3).Select(s => s.Headline));

        // With the single-game stories gone, it is the best true story of the night.
        void Move(int from, int to, int points)
        {
            var rows = slate.SelectMany(g => g.PlayerGameStats).ToArray();
            rows.Single(p => p.PlayerId == from).Points -= points;
            rows.Single(p => p.PlayerId == to).Points += points;
        }
        Move(1, 102, 40);
        Move(2, 202, 25);
        Assert.Equal("Complete slate, no qualifying story.", MorningPaper.Select(edition, scores, slate).Blocker);
        Assert.Equal("Complete slate, no qualifying story.",
            MorningPaper.Select(edition, scores, slate, SeasonPicks.From([])).Blocker);
        var quiet = MorningPaper.Select(edition, scores, slate, brief);
        Assert.Null(quiet.Blocker);
        Assert.Equal("Player 3 scored 39, topping a personal season high of 29", Assert.Single(quiet.Stories).Headline);
    }

    [Fact]
    public async Task UnnamedQuietCandidatesLeaveTheFirstPrintableStoryInCharge()
    {
        var slate = await SeasonDesk.Slate(db, Night);
        var game = slate.Single(g => g.HomeTeamId == 3);
        var scores = new FinalScore(game.Id, 3, game.HomeScore, 4, game.VisitorScore);
        SeasonStory High(int player, int baseline)
        {
            PlayerLine Row(string id, DateOnly date, int points) => new(id, date, 3, player, points);
            var points = game.PlayerGameStats.Single(p => p.PlayerId == player).Points;
            var window = ScoringWindow.Measure(Enumerable.Range(1, 5).Select(i => Row($"{i}", Night.AddDays(-i), baseline))
                .Append(Row(game.Id, Night, points)), game.Id)!;
            return new(SeasonAngle.High, window, new(game.HomeScore, 4, game.VisitorScore), null, null, []);
        }
        var rows = game.PlayerGameStats.ToDictionary(p => p.PlayerId);
        rows[301].Points += 25;
        rows[303].Points -= 10;
        rows[304].Points -= 10;
        rows[305].Points -= 5;
        var picks = SeasonPicks.From([High(3, 25), High(301, 27)]);
        Assert.Null(picks.Lead);
        Assert.Equal(2, picks.Briefs.Count);
        game.PlayerGameStats.Single(p => p.PlayerId == 3).Player = new();
        var list = MorningPaper.Select(Night.AddDays(1), [scores], [game], picks);
        Assert.Equal(301, list.Stories.First().PlayerId);
    }

    private sealed class ListClient(HttpClient http, IEnumerable<PlayerLine> log)
        : NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance)
    {
        public bool Down { get; set; }
        public bool OlderDown { get; init; }
        public bool OlderStale { get; init; }
        public DateOnly? OlderDate { get; init; }
        public DateOnly? NewerDate { get; init; }
        public string[]? NewerExtra { get; init; }
        public FinalScore[]? NewerGames { get; init; }
        public FinalScore[] Board { get; init; } = [];
        public string[] Extra { get; init; } = [];
        public string ExtraId { get; init; } = "0022300098";
        public DateOnly Date { get; set; }
        public DateOnly[]? Schedule { get; init; }
        public string SeasonYear { get; init; } = "2023-24";
        public string LastGame { get; init; } = "0022300500";
        public string? NoScore { get; init; }

        private ScoreboardV2Response Scoreboard()
        {
            static List<JsonElement> Row(params object[] cells) => cells.Select(c => JsonSerializer.SerializeToElement(c)).ToList();
            var date = $"{OlderDate ?? Date:yyyy-MM-dd}T00:00:00";
            var games = Board.Select(s => OlderStale ? Row(date, s.Id, s.HomeId, s.AwayId, 1, "7:00 pm ET") : Row(date, s.Id, s.HomeId, s.AwayId, 3, "Final")).ToList();
            games.AddRange(Extra.Select(text => Row(date, ExtraId, 1, 2, 1, text)));
            return new()
            {
                ResultSets =
                [
                    new() { Name = "GameHeader", Headers = ["GAME_DATE_EST", "GAME_ID", "HOME_TEAM_ID", "VISITOR_TEAM_ID", "GAME_STATUS_ID", "GAME_STATUS_TEXT"], RowSet = games },
                    new() { Name = "LineScore", Headers = ["TEAM_ID", "GAME_ID", "PTS"],
                        RowSet = Board.Where(s => s.Id != NoScore).SelectMany(s => new[] { Row(s.HomeId, s.Id, s.Home), Row(s.AwayId, s.Id, s.Away) }).ToList() }
                ]
            };
        }
        public int Calls { get; private set; }

        public static LeagueGameFinderResponse Response(IEnumerable<PlayerLine> log) => new()
        {
            ResultSets = [new GameFinderResultSet
            {
                Headers = ["GAME_ID", "GAME_DATE", "TEAM_ID", "PLAYER_ID", "PTS"],
                RowSet = log.Select(l => new object[] { l.GameId, l.Date, l.TeamId, l.PlayerId, l.Points }
                    .Select(v => JsonSerializer.SerializeToElement(v)).ToList()).ToList()
            }]
        };

        public override Task<T?> GetAsync<T>(string endpoint, Dictionary<string, string>? parameters = null,
            CancellationToken ct = default) where T : default
        {
            if (Down) throw new HttpRequestException("Timed out.");
            if (endpoint == "scoreboardv3")
            {
                if (NoScore != null) throw new HttpRequestException("Timed out.");
                static ScoreboardV3Response.Game Game(string id, int status, string text, int home, int homeScore, int away, int awayScore) => new()
                    { GameId = id, GameStatus = status, GameStatusText = text, HomeTeam = new() { TeamId = home, Score = homeScore }, AwayTeam = new() { TeamId = away, Score = awayScore } };
                return Task.FromResult((T?)(object)new ScoreboardV3Response { Scoreboard = new()
                {
                    GameDate = NewerDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? parameters!["GameDate"],
                    Games = [.. (NewerGames ?? Board).Select(s => Game(s.Id, 3, "Final", s.HomeId, s.Home, s.AwayId, s.Away)), .. NewerGames == null ? (NewerExtra ?? Extra).Select(text => Game(ExtraId, 1, text, 1, 0, 2, 0)) : []]
                } });
            }
            if (endpoint == "scoreboardv2")
            {
                if (OlderDown) throw new JsonException("No body.");
                Date = DateOnly.ParseExact(parameters!["GameDate"], "MM/dd/yyyy", CultureInfo.InvariantCulture);
                return Task.FromResult((T?)(object)Scoreboard());
            }
            if (endpoint == "scheduleleaguev2")
            {
                if (Schedule == null) throw new HttpRequestException("Timed out.");
                Assert.Equal("2023-24", parameters!["Season"]);
                return Task.FromResult((T?)(object)new ScheduleLeagueV2Response { LeagueSchedule = new()
                {
                    SeasonYear = SeasonYear,
                    GameDates = Schedule.Select(d => new ScheduleDate
                        { GameDate = d.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture) + " 00:00:00", Games = [new() { GameId = LastGame }] }).ToList()
                } });
            }
            Assert.Equal("leaguegamelog", endpoint);
            Assert.Equal("2023-24", parameters!["Season"]);
            Calls++;
            return Task.FromResult((T?)(object)Response(log));
        }
    }
}
