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
        var page = JsonSerializer.SerializeToElement(await SeasonDesk.Replay(db, log, Night.AddDays(1)), EditionStore.Json);
        if (Environment.GetEnvironmentVariable("SEASON_REPLAY_OUTPUT") is { Length: > 0 } path)
            await File.WriteAllTextAsync(path, page.GetRawText());
        Assert.True(page.GetProperty("reconstructed").GetBoolean());
        Assert.Equal("2023-12-10", page.GetProperty("edition").GetString());
        Assert.Equal("2023-12-09", page.GetProperty("gameDate").GetString());
        var stories = page.GetProperty("briefs").EnumerateArray().Prepend(page.GetProperty("lead")).ToArray();
        Assert.Equal(3, stories.Length);
        var headlines = stories.Select(s => s.GetProperty("headline").GetString()).ToArray();
        Assert.Contains("Player 1 scored 60, topping a personal season high of 39", headlines);
        Assert.Contains("Player 4 scored 2 after averaging 30.0 over 8 games", headlines);
        Assert.Contains("Player 3 scored at least 39 in 3 straight games played", headlines);
        // The chart shows the same games the claim was proven on.
        Assert.Equal(new[] { 17, 0, 4, 5, 4, 6, 6, 39, 60 },
            stories[0].GetProperty("scores").EnumerateArray().Select(s => s.GetInt32()));
        Assert.Equal("Player 1", stories[0].GetProperty("player").GetString());
        Assert.Equal(1, stories[0].GetProperty("teamId").GetInt32());
        Assert.All(stories, s => Assert.Matches(@"^T\d \d+ · T\d \d+$", s.GetProperty("result").GetString()));
    }

    [Fact]
    public async Task ReplayRefusesASlateThatDiffersFromTheLog()
    {
        var edition = Night.AddDays(1);
        var last = games[^1].Id;
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            SeasonDesk.Replay(db, log.Where(l => l.GameId != last).ToArray(), edition));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            SeasonDesk.Replay(db, log.Where(l => l.GameId != last || l.PlayerId != 3).ToArray(), edition));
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

        var store = new EditionStore(dir.FullName);
        var draft = store.Tick(early, EditionStore.KeepChoice(null, plain, plain));
        // Nobody has chosen yet, so the better list wins.
        Assert.Same(ranked, EditionStore.KeepChoice(draft, ranked, plain));
        store.Choose(early, draft.Version, "A");
        var done = store.Tick(early.AddMinutes(30), EditionStore.KeepChoice(store.Read(edition), ranked, plain));
        Assert.Equal("published", done.Status);
        Assert.Equal(plain.Stories[0], done.Lead);
    }

    [Fact]
    public async Task AStoredChangeIsCheckedAgainstTheKeptLog()
    {
        using var http = new HttpClient();
        var nba = new ListClient(http, log);
        Assert.Equal(1, (await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName))!.Lead!.Evidence.Featured.PlayerId);
        (await db.PlayerGameStats.FirstAsync(p => p.PlayerId == 1)).Points++;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var next = await SeasonDesk.Latest(nba, db, Night, Scores, dir.FullName);
        Assert.DoesNotContain(next!.Decisions, d => d.Candidate.Evidence.Featured.PlayerId == 1);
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
    public async Task AStoryBelowTheLeadScoreLeadsOnlyWhenNothingElseCan()
    {
        var slate = await SeasonDesk.Slate(db, Night);
        var scores = slate.Select(g => new FinalScore(g.Id, g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore)).ToArray();
        var edition = Night.AddDays(1);
        // Player 3's 39 after a steady run of 29s is worth a brief and not a lead.
        var game = slate.Single(g => g.HomeTeamId == 3);
        ScoringRow Row(string id, DateOnly day, int points) => new(id, day, 3, 3, points, id);
        var window = ScoringWindow.Measure(Enumerable.Range(0, 5).Select(i => Row($"{i}", Night.AddDays(i - 5), 29))
            .Append(Row(game.Id, Night, 39)), game.Id)!;
        var brief = ScoringSelection.Select([new SeasonClaim(SeasonAngle.High, window,
            new(new(game.Id, Night, 3, game.HomeScore, 4, game.VisitorScore, ""), []))]);
        Assert.Null(brief.Lead);
        Assert.Single(brief.Briefs);

        var paper = MorningPaper.Select(edition, scores, slate, brief);
        Assert.Equal(new[] { "Player 1 scored 60", "Player 3 scored 39, topping a personal season high of 29" },
            paper.Stories.Take(2).Select(s => s.Headline));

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
            MorningPaper.Select(edition, scores, slate, ScoringSelection.Select([])).Blocker);
        var quiet = MorningPaper.Select(edition, scores, slate, brief);
        Assert.Null(quiet.Blocker);
        Assert.Equal("Player 3 scored 39, topping a personal season high of 29", Assert.Single(quiet.Stories).Headline);
    }

    private sealed class ListClient(HttpClient http, IEnumerable<PlayerLine> log)
        : NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance)
    {
        public bool Down { get; set; }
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
            Assert.Equal("leaguegamelog", endpoint);
            Assert.Equal("2023-24", parameters!["Season"]);
            Calls++;
            return Task.FromResult((T?)(object)Response(log));
        }
    }
}
