using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Desk;

namespace NbaDashboard.Api.Tests;

public class DeskTests : IDisposable
{
    private readonly DirectoryInfo dir = Directory.CreateTempSubdirectory();
    private static readonly DateTime Morning = new(2026, 12, 12, 6, 30, 0);
    private static readonly DateOnly Date = DateOnly.FromDateTime(Morning);
    public void Dispose() => dir.Delete(true);

    private static Shortlist Sample()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        return MorningPaper.Select(Date, scores, games);
    }

    [Fact]
    public void OpposingScorersAndTheirFinishCanShareThePage()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        var game = games[2];
        foreach (var team in game.PlayerGameStats.GroupBy(p => p.TeamId))
        {
            var rows = team.OrderBy(p => p.PlayerId).ToArray();
            rows[0].Points = team.Sum(p => p.Points) - 52;
            foreach (var row in rows.Skip(1)) row.Points = 13;
        }
        var list = MorningPaper.Select(Date, [scores[2]], [game]);
        Assert.Equal(new int?[] { 60, 50, null }, list.Stories.Select(s => s.PlayerId));
    }

    [Fact]
    public void TenEditorChoicesKeepTheirRanksAcrossMovesAndPublication()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        var dense = Enumerable.Range(0, 12).Select(i =>
        {
            var game = DeskDemo.Fixture(Date).Games[0];
            game.Id = $"002demo{i:D3}";
            return game;
        }).ToArray();
        var list = MorningPaper.Select(Date, dense.Reverse().Select(g => scores[0] with { Id = g.Id }).ToArray(), dense);
        Assert.Equal(dense.Take(10).Select(g => g.Id), list.Stories.Select(s => s.GameId));
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var draft = store.Tick(Morning, list);
        var keys = list.Stories.Select(s => s.Key).ToArray();
        Assert.Equal(keys.Take(3), draft.Front.Select(s => s.Key));
        draft = store.SetTagline(Morning, draft.Version, draft.Revision, "Original lead");
        var moved = store.Move(Morning, draft.Version, draft.Revision, keys[9], EditionStore.StorySlot.Lead);
        Assert.Throws<InvalidOperationException>(() =>
            store.Move(Morning, draft.Version, draft.Revision, keys[0], EditionStore.StorySlot.Lead));
        store = new EditionStore(dir.FullName, EditionSource.Nba);
        var brief = store.Move(Morning, moved.Version, moved.Revision, keys[9], EditionStore.StorySlot.SecondBrief);
        Assert.Equal(new[] { keys[0], keys[1], keys[9] }, brief.Front.Select(s => s.Key));
        Assert.Equal("Original lead", brief.Tagline);
        Assert.Equal(keys, brief.List.Stories.Select(s => s.Key));
        store.Move(Morning, brief.Version, brief.Revision, keys[1], EditionStore.StorySlot.OffPage);
        store.Tick(Morning.AddMinutes(30), list);
        Assert.Equal(new[] { dense[0].Id, dense[9].Id },
            Page()!.Value.GetProperty("stories").EnumerateArray().Select(s => s.GetProperty("gameId").GetString()));
    }

    [Fact]
    public async Task ScheduledMorningRetriesWithoutAnEditorAndChecksTheDatedFile()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var local = Morning;
        var calls = new List<string>();
        Task<int> Run(int hour, int minute)
        {
            local = Morning.Date.AddHours(hour).AddMinutes(minute);
            return MorningSchedule.Run(dir.FullName, () => local, command =>
            {
                calls.Add(command);
                if (command == "sync-yesterday" || local.Hour == 7 && local.Minute == 0) return Task.FromResult(1);
                store.Tick(local, Sample(), scheduled: true);
                return Task.FromResult(0);
            });
        }

        Assert.Equal(1, await Run(6, 0));
        Assert.Equal(0, await Run(6, 30));
        Assert.Null(store.Release(Date));
        Assert.Equal(1, await Run(7, 0));
        Assert.Null(store.Release(Date));
        Assert.Equal(1, await Run(7, 45));
        Assert.Equal("complete", store.Release(Date)?.Status);
        Assert.Equal(0, await Run(7, 45));
        Assert.Equal(0, await Run(9, 0));
        Assert.Equal(["sync-yesterday", "tick", "tick", "sync-yesterday", "tick"], calls);

        File.Delete(Path.Combine(dir.FullName, "public", "2026-12-12.json"));
        Assert.Equal(3, await MorningSchedule.Run(dir.FullName, () => local, _ => Task.FromResult(1)));

    }

    [Fact]
    public async Task EveryRunFetchesAgainWhileTheNightIsIncomplete()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var calls = new List<string>();
        var list = Sample() with { Blocker = "Check player coverage and points.", Stories = [], Reason = "One of 3 box scores didn’t pass our checks." };
        Task<int> Run(int hour, int minute) => MorningSchedule.Run(dir.FullName, () => Morning.Date.AddHours(hour).AddMinutes(minute), command =>
        {
            calls.Add(command);
            if (command == "tick") store.Tick(Morning.Date.AddHours(hour).AddMinutes(minute), list, scheduled: true);
            return Task.FromResult(0);
        });
        await Run(6, 30);
        Assert.Equal(["tick"], calls);
        // A slow container start still counts as the seven o'clock run.
        await Run(7, 2);
        Assert.Null(store.Release(Date));
        list = Sample();
        await Run(7, 15);
        Assert.NotNull(store.Release(Date));
        Assert.Equal(["tick", "sync-yesterday", "tick", "sync-yesterday", "tick"], calls);
        Assert.Equal(0, await Run(7, 30));
    }

    [Fact]
    public async Task ACheckedNightWithoutAStoryIsNotFetchedAgain()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var calls = new List<string>();
        foreach (var at in new[] { Morning, Morning.AddMinutes(15), Morning.AddMinutes(45) })
            await MorningSchedule.Run(dir.FullName, () => at, command =>
            {
                calls.Add(command);
                store.Tick(at, Sample() with { Blocker = "Complete slate, no qualifying story.", Stories = [] }, scheduled: true);
                return Task.FromResult(0);
            });
        Assert.Equal(["tick", "tick", "tick"], calls);
    }

    [Fact]
    public async Task ScheduledMorningRespectsLocksHoldsAndPreviousIssues()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        store.Tick(Morning.AddHours(1), Sample());
        Task<int> Run(DateTime local) => MorningSchedule.Run(dir.FullName, () => local, command =>
        {
            Assert.Equal("tick", command);
            store.Tick(local, Shortlist.Unconfirmed(Date.AddDays(1)), scheduled: true);
            return Task.FromResult(0);
        });
        var next = Morning.AddDays(1);
        using (File.Open(Path.Combine(dir.FullName, ".morning.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            await Assert.ThrowsAsync<IOException>(() => Run(next));
            Assert.Equal(3, await Run(next.AddHours(2.5)));
        }
        Assert.Null(store.Read(Date.AddDays(1)));
        Assert.Equal(3, await Run(next.AddHours(2.5)));
        Assert.Equal(0, await Run(next));
        store.Choose(next, store.Read(Date.AddDays(1))!.Version, "hold");
        Assert.Equal(0, await Run(next.AddHours(2)));
        Assert.Equal(2, await Run(next.AddHours(2.5)));
        Assert.Null(store.Release(Date.AddDays(1)));
        Assert.Equal(Date, store.Release(Date)?.Edition);
    }

    [Fact]
    public async Task FinalCheckRequiresVerifiedContent()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var issue = Shortlist.Unconfirmed(Date);
        Task<int> Run(DateTime local) => MorningSchedule.Run(dir.FullName, () => local, _ =>
        {
            store.Tick(local, issue, scheduled: true);
            return Task.FromResult(0);
        });
        Assert.Equal(0, await Run(Morning.AddHours(2)));
        Assert.Null(store.Release(Date));
        Assert.Equal(3, await Run(Morning.AddHours(2.5)));
        Assert.Null(store.Release(Date));
        var (scores, games) = DeskDemo.Fixture(Date);
        issue = MorningPaper.WithoutEveryFinal(Date, scores.Length + 1, scores, games);
        store.Tick(Morning.AddHours(2.5).AddMinutes(1), issue, scheduled: true);
        Assert.Null(store.Release(Date));
        Assert.Equal(0, await Run(Morning.AddHours(2.5)));
        Assert.Equal("limited", store.Release(Date)?.Status);
        Assert.NotEmpty(store.Release(Date)!.Finals);
    }

    [Theory]
    [InlineData("2024-03-01", "2024-02-29", false)]
    [InlineData("2024-03-01", "2024-02-29", true)]
    [InlineData("2025-01-01", "2024-12-31", false)]
    [InlineData("2025-01-01", "2024-12-31", true)]
    public void DatedDemoReplaysTheOriginalSelector(string edition, string provider, bool incomplete)
    {
        var date = DateOnly.ParseExact(edition, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        JsonElement Replay() => JsonSerializer.SerializeToElement(DeskDemo.Run(date, incomplete), EditionStore.Json);
        var demo = Replay();
        Assert.Equal(demo.GetRawText(), Replay().GetRawText());
        Assert.Equal(edition, demo.GetProperty("edition").GetString());
        Assert.Equal(provider, demo.GetProperty("gameDate").GetString());
        var list = demo.GetProperty("draft").GetProperty("list").Deserialize<Shortlist>(EditionStore.Json)!;
        Assert.Equal(date, list.Edition);
        if (incomplete)
        {
            Assert.Equal("Check player coverage and points for 002demo002.", list.Blocker);
            Assert.Empty(list.Stories);
            Assert.Equal("waiting", demo.GetProperty("status").GetString());
            Assert.Equal(JsonValueKind.Null, demo.GetProperty("lead").ValueKind);
            return;
        }

        Assert.Null(list.Blocker);
        Assert.Equal(new Story[]
        {
            new("002demo001", "share", "Sam Rivers outscored his teammates 54–48", "OAK 98 · FOX 102", 206, 10, 54, 48, 1, "Sam Rivers"),
            new("002demo002", "scoring", "Alex Lake scored 51", "BAY 107 · ELM 116", 151, 30, 51, 65, 3, "Alex Lake"),
            new("002demo003", "finish", "SEA won by a single point", "SEA 109 · ASH 108", 100, TeamId: 6)
        }, list.Stories.Select(s => s with { Article = null }));
        Assert.Equal("published", demo.GetProperty("status").GetString());
        Assert.Equal(demo.GetProperty("draft").GetProperty("list").GetProperty("stories")[0].GetRawText().Replace(" ", ""),
            demo.GetProperty("lead").GetRawText().Replace(" ", ""));
        Assert.Equal("fictional", demo.GetProperty("paper").GetProperty("source").GetString());
    }

    [Theory]
    [InlineData("1800-01-02", "complete", 0)]
    [InlineData("1800-01-02", "incomplete", 0)]
    [InlineData("2023-02-29", "complete", 1)]
    [InlineData("0001-01-01", "incomplete", 1)]
    [InlineData("2024-03-01", "unknown", 1)]
    public async Task DemoCommandUsesGregorianDatesAcrossHostCalendars(string date, string scenario, int expected)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            // The default Saudi calendar cannot represent the valid Gregorian date above.
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            Assert.Equal(expected, await DeskCommand.Run(["demo", date, scenario]));
            Assert.Equal("ar-SA", CultureInfo.CurrentCulture.Name);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectionIgnoresWallClockTimestamps(bool incomplete)
    {
        var date = new DateOnly(2024, 3, 11);
        var snapshot = new DateTime(2024, 3, 11, 11, 0, 0, DateTimeKind.Utc);
        Shortlist SelectAt(DateTime now)
        {
            var (scores, games) = DeskDemo.Fixture(date, incomplete);
            foreach (var game in games)
            {
                Assert.Equal(DateTimeKind.Utc, game.Date.Kind);
                Assert.Equal(new DateTime(2024, 3, 10, 0, 0, 0, DateTimeKind.Utc), game.Date);
                Assert.Equal(snapshot, game.IngestedAt);
                game.IngestedAt = now;
                foreach (var team in new[] { game.HomeTeam, game.VisitorTeam })
                {
                    Assert.Equal(snapshot, team.UpdatedAt);
                    team.UpdatedAt = now;
                }
                foreach (var row in game.PlayerGameStats)
                {
                    Assert.Equal(snapshot, row.Player.UpdatedAt);
                    row.Player.UpdatedAt = now;
                }
            }
            return MorningPaper.Select(date, scores, games);
        }

        var early = SelectAt(DateTime.UnixEpoch);
        var late = SelectAt(DateTime.UnixEpoch.AddYears(100));
        Assert.Equal(early.Edition, late.Edition);
        Assert.Equal(early.Blocker, late.Blocker);
        Assert.Equal(JsonSerializer.Serialize(early), JsonSerializer.Serialize(late));
    }

    [Fact]
    public void SelectsDistinctAnglesRegardlessOfInputOrder()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        var list = MorningPaper.Select(Date, scores.Reverse().ToArray(), games);
        Assert.Equal(JsonSerializer.Serialize(Sample().Stories), JsonSerializer.Serialize(list.Stories));
        Assert.Equal(new[] { "share", "scoring", "finish" }, list.Stories.Select(x => x.Angle));
        Assert.Equal(48, list.Stories[0].Teammates);
    }

    [Theory]
    [InlineData("points")]
    [InlineData("score")]
    [InlineData("identity")]
    [InlineData("date")]
    [InlineData("missing")]
    [InlineData("empty")]
    [InlineData("postseason")]
    public void BadSlateBlocksEvenOtherGoodGames(string issue)
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        switch (issue)
        {
            case "points": games[1].PlayerGameStats.First().Points++; break;
            case "score": scores[1] = scores[1] with { Away = 100 }; break;
            case "identity": games[1].PlayerGameAdvanced.First().PlayerId++; break;
            case "date": games[1].Date = Morning; break;
            case "missing": games = games[..1]; break;
            case "empty": scores = []; games = []; break;
            case "postseason": games[1].Postseason = true; break;
        }
        var list = MorningPaper.Select(Date, scores, games);
        Assert.NotNull(list.Blocker);
        Assert.Empty(list.Stories);
    }

    [Fact]
    public void OverrideSurvivesRestartAndTheOtherPicksRunAsBriefs()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Fictional);
        var draft = store.Tick(Morning, Sample());
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, "old", "B"));
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, draft.Version, "D"));
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning.AddMinutes(30), draft.Version, "A"));
        store.Choose(Morning, draft.Version, "B");
        var fresh = new EditionStore(dir.FullName, EditionSource.Fictional);
        var edition = fresh.Tick(Morning.AddMinutes(30), Sample());
        Assert.Equal("published", edition.Status);
        Assert.Equal("scoring", edition.Lead!.Angle);
        var path = Path.Combine(dir.FullName, "public", "2026-12-12.json");
        var content = File.ReadAllText(path);
        var page = JsonDocument.Parse(content).RootElement;
        Assert.Equal(new[] { "2026-12-12-002demo002-scoring-30", "2026-12-12-002demo001-share-10", "2026-12-12-002demo003-finish-6" },
            page.GetProperty("stories").EnumerateArray().Select(b => b.GetProperty("id").GetString()));
        Assert.Equal((2, "fictional", "complete", "played"), (page.GetProperty("schemaVersion").GetInt32(), page.GetProperty("source").GetString(),
            page.GetProperty("status").GetString(), page.GetProperty("schedule").GetString()));
        Assert.False(page.GetProperty("reconstructed").GetBoolean());
        Assert.False(page.TryGetProperty("decision", out _));
        fresh.Tick(Morning.AddHours(1), new(Date, "late", []));
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void HoldSurvivesNewEvidenceAndResetRestoresAuto()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Fictional);
        var draft = store.Tick(Morning, Sample());
        store.Choose(Morning, draft.Version, "hold");
        Assert.Null(store.Tick(Morning, Sample()).Lead);
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, draft.Version, "B"));
        var changed = store.Tick(Morning, new(Date, null, Sample().Stories[1..]));
        Assert.Equal("hold", changed.Decision);
        Assert.Equal("held", changed.Status);
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, draft.Version, "reset"));
        store.Choose(Morning, changed.Version, "reset");
        Assert.Equal("share", store.Tick(Morning.AddMinutes(30), Sample()).Lead!.Angle);
    }

    private JsonElement? Page()
    {
        var path = Path.Combine(dir.FullName, "public", "2026-12-12.json");
        return File.Exists(path) ? JsonDocument.Parse(File.ReadAllText(path)).RootElement : null;
    }

    [Fact]
    public void StoriesCarryAnArticleEvidenceAndAnEditorsTagline()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var draft = store.Tick(Morning, Sample());
        store.SetTagline(Morning, draft.Version, draft.Revision, "A night to frame.");
        store.Tick(Morning.AddMinutes(30), Sample());
        var stories = Page()!.Value.GetProperty("stories").EnumerateArray().ToArray();
        string[] Body(int i) => stories[i].GetProperty("body").EnumerateArray().Select(b => b.GetString()!).ToArray();
        // The fixture's teams have no city, so the text uses their abbreviation.
        const string summary = "FOX beat OAK 102–98. Sam Rivers scored 54 points for FOX, and the rest of the team combined for 48.";
        Assert.Equal("A night to frame.", stories[0].GetProperty("deck").GetString());
        // Three players tied for OAK's lead, so no line names one of them.
        Assert.Equal(new[] { summary }, Body(0));
        Assert.Equal("ELM beat BAY 116–107. Alex Lake scored 51 points for ELM, and the rest of the team combined for 65.",
            stories[1].GetProperty("deck").GetString());
        Assert.Equal(new[] { "Sample led SEA with 23 points. Kit Park led ASH with 27 points." }, Body(2));
        var table = stories[0].GetProperty("evidence");
        Assert.Equal(102, table.GetProperty("rows").EnumerateArray().Last()[1].GetInt32());
        Assert.Equal(102, table.GetProperty("rows").EnumerateArray().SkipLast(1).Sum(r => r[1].GetInt32()));
        Assert.Equal("NBA box score, checked against the final score.", stories[0].GetProperty("sources")[0].GetString());
        Assert.Equal(0, stories[0].GetProperty("game").GetProperty("overtimes").GetInt32());
    }

    [Fact]
    public void EveryTeamThatPlayedHasOneStory()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        store.Tick(Morning.AddMinutes(30), Sample());
        var page = Page()!.Value;
        (int?, string) Told(JsonElement s) => (s.GetProperty("teamId").GetInt32(), s.GetProperty("headline").GetString()!);
        var teams = page.GetProperty("teamStories").EnumerateArray().ToArray();
        // FOX, ELM and SEA already have a story in the paper. Three players share OAK's lead and three share BAY's, so nobody is named.
        Assert.Equal([(2, "OAK lost to FOX"), (4, "BAY lost to ELM"), (5, "Kit Park led ASH with 27 in a loss to SEA")], teams.Select(Told));
        Assert.Equal([1, 3, 6], page.GetProperty("stories").EnumerateArray().Select(s => s.GetProperty("teamId").GetInt32()));
        Assert.Equal("2026-12-12-002demo001-share-10", Assert.Single(teams[0].GetProperty("related").EnumerateArray()).GetString());
        Assert.Equal("ELM beat BAY 116–107.", teams[1].GetProperty("deck").GetString());
        Assert.Equal(JsonValueKind.Null, teams[1].GetProperty("figure").ValueKind);
    }

    [Fact]
    public void ATeamStorySurvivesAMissingNameAndNeverComesFromAnUncheckedSlate()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        games[2].PlayerGameStats.Single(p => p.PlayerId == 50).Player.FirstName = "";
        var list = MorningPaper.Select(Date, scores, games);
        Assert.Equal("ASH lost to SEA", list.Teams!.Single(s => s.TeamId == 5).Headline);
        Assert.Equal(6, list.Teams!.Length);
        (scores, games) = DeskDemo.Fixture(Date, incomplete: true);
        Assert.Null(MorningPaper.Select(Date, scores, games).Teams);
        Assert.Null(Shortlist.Quiet(Date).Teams);
    }

    [Fact]
    public void AConfirmedQuietDayRunsAtSeven()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        Assert.Equal("ready", store.Tick(Morning, Shortlist.Quiet(Date)).Status);
        Assert.Null(Page());
        Assert.Equal("published", store.Tick(Morning.AddMinutes(30), Shortlist.Quiet(Date)).Status);
        var page = Page()!.Value;
        Assert.Equal(("complete", "confirmedEmpty", 0), (page.GetProperty("status").GetString(),
            page.GetProperty("schedule").GetString(), page.GetProperty("stories").GetArrayLength()));
    }

    [Theory]
    [InlineData("incomplete", "limited", "played", "One of 3 box scores didn’t pass our checks by the morning cutoff, so this edition carries verified finals only.", 3)]
    [InlineData("unconfirmed", "limited", "unconfirmed", null, 0)]
    [InlineData("nothing", "complete", "played", null, 3)]
    public void AnEditionWithoutALeadWaitsForTheLastCall(string night, string status, string schedule, string? reason, int finals)
    {
        var (scores, games) = DeskDemo.Fixture(Date, night == "incomplete");
        if (night == "nothing")
            foreach (var game in games)
            {
                // Level every scorer out and widen the one-point game.
                foreach (var team in game.PlayerGameStats.GroupBy(p => p.TeamId))
                {
                    var total = team.Sum(p => p.Points);
                    foreach (var (p, i) in team.Select((p, i) => (p, i))) p.Points = total / 5 + (i < total % 5 ? 1 : 0);
                }
                if (game.Id != "002demo003") continue;
                game.PlayerGameStats.First(p => p.TeamId == game.HomeTeamId).Points -= 5;
                game.HomeScore -= 5;
                scores[2] = scores[2] with { Home = game.HomeScore };
            }
        var list = night == "unconfirmed" ? Shortlist.Unconfirmed(Date) : MorningPaper.Select(Date, scores, games);
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        store.Tick(Morning.AddMinutes(30), list);
        store.Tick(Morning.AddMinutes(119), list);
        Assert.Null(Page());
        Assert.Equal("published", store.Tick(Morning.AddHours(2), list).Status);
        var page = Page()!.Value;
        Assert.Equal((status, schedule, reason, finals), (page.GetProperty("status").GetString(), page.GetProperty("schedule").GetString(),
            page.GetProperty("reason").GetString(), page.GetProperty("finals").GetArrayLength()));
        Assert.Equal(0, page.GetProperty("stories").GetArrayLength());
        Assert.DoesNotContain("sync", page.GetRawText());
    }

    [Fact]
    public void AHoldStillStopsEveryEdition()
    {
        foreach (var list in new[] { Shortlist.Quiet(Date), Shortlist.Unconfirmed(Date), Sample() })
        {
            var store = new EditionStore(Path.Combine(dir.FullName, list.Schedule + list.Stories.Length), EditionSource.Nba);
            var draft = store.Tick(Morning, list);
            store.Choose(Morning, draft.Version, "hold");
            Assert.Equal("held", store.Tick(Morning.AddHours(2), list).Status);
            Assert.Empty(dir.GetDirectories("public", SearchOption.AllDirectories));
        }
    }

    [Fact]
    public void ATaglineLastsWhileItsLeadsFactsDo()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var list = Sample();
        var draft = store.Tick(Morning, list);
        store.SetTagline(Morning, draft.Version, draft.Revision, "Keep me.");
        Assert.Equal("Keep me.", store.Tick(Morning, list with { Stories = list.Stories[..2] }).Tagline);
        Shortlist corrected = list with { Stories = [list.Stories[0] with { Points = 55 }, .. list.Stories[1..]] };
        Assert.Null(store.Tick(Morning, corrected).Tagline);
    }

    [Fact]
    public void ATeammateWithoutAStoredNameStillPrints()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        games[0].PlayerGameStats.Last(p => p.TeamId == 1).Player.FirstName = "";
        var rows = MorningPaper.Select(Date, scores, games).Stories[0].Article!.Evidence.Rows;
        Assert.Contains(rows, r => r[0] is "Name not stored");
    }

    [Fact]
    public void ADraftFromAnEarlierReleaseKeepsItsLeadAndTagline()
    {
        // What the first release saved: fewer story fields and a version made from the whole file.
        var old = Sample().Stories.Select(s => new { s.GameId, s.Angle, s.Headline, s.Result, s.Priority, s.PlayerId, s.Points, s.Teammates });
        File.WriteAllText(Path.Combine(dir.FullName, "2026-12-12.json"), JsonSerializer.Serialize(new
        {
            list = new { edition = Date, blocker = (string?)null, stories = old }, version = "FDD5B391B1A4B3AD",
            decision = "B", status = "ready", tagline = "Lake arrives.", revision = 2
        }, EditionStore.Json));
        var store = new EditionStore(dir.FullName, EditionSource.Nba);
        var next = store.Tick(Morning, Sample());
        Assert.Equal(("B", "Lake arrives.", 2L, "FDD5B391B1A4B3AD"), (next.Decision, next.Tagline, next.Revision, next.Version));
        store.Tick(Morning.AddMinutes(30), Sample());
        var lead = Page()!.Value.GetProperty("stories")[0];
        Assert.Equal(("Alex Lake scored 51", "Lake arrives."), (lead.GetProperty("headline").GetString(), lead.GetProperty("deck").GetString()));
        Assert.StartsWith("ELM beat BAY 116–107.", lead.GetProperty("body")[0].GetString());
    }

    [Fact]
    public void MissedWindowDoesNotPublish()
    {
        var store = new EditionStore(dir.FullName, EditionSource.Fictional);
        store.Tick(Morning.AddHours(3), Sample());
        Assert.False(Directory.Exists(Path.Combine(dir.FullName, "public")));
    }

    [Fact]
    public void ScoreboardChecksDateAndFinalStatus()
    {
        var board = JsonSerializer.Deserialize<ScoreboardV2Response>("""
            {"ResultSets":[
               {"Name":"GameHeader","Headers":["GAME_DATE_EST","GAME_ID","HOME_TEAM_ID","VISITOR_TEAM_ID","GAME_STATUS_ID"],
                "RowSet":[["2026-12-11T00:00:00","002demo001",1,2,3]]},
               {"Name":"LineScore","Headers":["TEAM_ID","GAME_ID","PTS"],
                "RowSet":[[2,"002demo001",98],[1,"002demo001",102]]}]}
            """)!;
        Assert.Equal(DeskDemo.Fixture(Date).Scores[0], DeskCommand.ParseBoard(board, Date.AddDays(-1)).Single());
        Assert.Throws<InvalidDataException>(() => DeskCommand.ParseBoard(board, Date));
        board.ResultSets[0].RowSet[0][4] = JsonSerializer.SerializeToElement(2);
        Assert.Throws<InvalidDataException>(() => DeskCommand.ParseBoard(board, Date.AddDays(-1)));
    }

    [Fact]
    public async Task CoverageRunsOnEmptyLocalDatabase()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        Assert.Contains("\"retries\":0", JsonSerializer.Serialize(await DeskCommand.Coverage(db)));
    }
}
