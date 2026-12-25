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
        }, list.Stories);
        Assert.Equal("published", demo.GetProperty("status").GetString());
        Assert.Equal(list.Stories[0], demo.GetProperty("lead").Deserialize<Story>(EditionStore.Json));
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
        Assert.Equal(early.Stories, late.Stories);
    }

    [Fact]
    public void SelectsDistinctAnglesRegardlessOfInputOrder()
    {
        var (scores, games) = DeskDemo.Fixture(Date);
        var list = MorningPaper.Select(Date, scores.Reverse().ToArray(), games);
        Assert.Equal(Sample().Stories, list.Stories);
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
        var store = new EditionStore(dir.FullName);
        var draft = store.Tick(Morning, Sample());
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, "old", "B"));
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, draft.Version, "D"));
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning.AddMinutes(30), draft.Version, "A"));
        store.Choose(Morning, draft.Version, "B");
        var fresh = new EditionStore(dir.FullName);
        var edition = fresh.Tick(Morning.AddMinutes(30), Sample());
        Assert.Equal("published", edition.Status);
        Assert.Equal("scoring", edition.Lead!.Angle);
        var path = Path.Combine(dir.FullName, "public", "2026-12-12.json");
        var content = File.ReadAllText(path);
        var page = JsonDocument.Parse(content).RootElement;
        Assert.Equal("scoring", page.GetProperty("lead").GetProperty("angle").GetString());
        Assert.Equal(new[] { "share", "finish" },
            page.GetProperty("briefs").EnumerateArray().Select(b => b.GetProperty("angle").GetString()));
        Assert.False(page.GetProperty("reconstructed").GetBoolean());
        Assert.False(page.TryGetProperty("decision", out _));
        fresh.Tick(Morning.AddHours(1), new(Date, "late", []));
        Assert.Equal(content, File.ReadAllText(path));
    }

    [Fact]
    public void HoldSurvivesNewEvidenceAndResetRestoresAuto()
    {
        var store = new EditionStore(dir.FullName);
        var draft = store.Tick(Morning, Sample());
        store.Choose(Morning, draft.Version, "hold");
        Assert.Null(store.Tick(Morning, Sample()).Lead);
        store.Choose(Morning, draft.Version, "B");
        var changed = store.Tick(Morning, new(Date, null, Sample().Stories[1..]));
        Assert.Equal("hold", changed.Decision);
        Assert.Equal("held", changed.Status);
        Assert.Throws<InvalidOperationException>(() => store.Choose(Morning, draft.Version, "reset"));
        store.Choose(Morning, changed.Version, "reset");
        Assert.Equal("share", store.Tick(Morning.AddMinutes(30), Sample()).Lead!.Angle);
    }

    [Fact]
    public void MissedWindowDoesNotPublish()
    {
        var store = new EditionStore(dir.FullName);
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
