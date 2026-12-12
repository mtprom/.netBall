using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Desk;
using NbaDashboard.Worker.Jobs;

namespace NbaDashboard.Api.Tests;

public class DailyReplayTests
{
    private static readonly DateOnly Edition = new(2024, 3, 1);

    private static byte[] Wire(DailyRevision issue) => JsonSerializer.SerializeToUtf8Bytes(issue, EditionStore.Json);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IngestedIssueSurvivesLaterResultsAndCorrections(bool incomplete)
    {
        var (scores, games) = DeskDemo.Fixture(Edition, incomplete);
        var morning = await Ingest(scores, games);
        var issue = DailyExample.Replay(Edition, [morning]);
        var before = Wire(issue);
        Assert.Equal(Wire(DailyExample.Build(Edition, incomplete)), before);
        Assert.Equal(incomplete ? "limited" : "complete", issue.Status);
        Assert.Equal(3, issue.Results.Length);
        Assert.Equal(30, issue.Coverage.Single(c => c.Field == "playerPoints").Observed);
        Assert.Equal(incomplete ? 29 : 30, issue.Coverage.Single(c => c.Field == "advancedRow").Observed);
        Assert.Equal(incomplete ? 0 : 3, issue.Stories.Length);

        // A later box repairs Lake's missing row and changes Rivers' line, name and final score.
        var (revised, boxes) = DeskDemo.Fixture(Edition);
        var scorer = boxes[0].PlayerGameStats.Single(p => p.PlayerId == 10);
        scorer.Player.FirstName = "Later Name";
        scorer.Points++;
        revised[0] = revised[0] with { Home = 103 };
        foreach (var game in boxes) game.IngestedAt = issue.Cutoff.UtcDateTime.AddTicks(1);
        var correction = await Ingest(revised, boxes);
        var (nextScores, nextGames) = DeskDemo.Fixture(Edition.AddDays(1));
        var nextDay = await Ingest(nextScores, nextGames);
        var after = Wire(DailyExample.Replay(Edition, [correction, morning, nextDay]));
        Assert.Equal(before, after);
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [nextDay, correction]));

        // Positive control: if available exactly at cutoff, the correction must win.
        var onTime = correction with { RetrievedAt = issue.Cutoff };
        var changed = DailyExample.Replay(Edition, [morning, onTime]);
        Assert.Equal("complete", changed.Status);
        Assert.Equal("Later Name outscored his teammates 55–48", changed.Stories[0].Headline);
        Assert.Equal(103, changed.Results[0].HomePoints);
        Assert.NotEqual(issue.RevisionId, changed.RevisionId);

        // Only the offline React test requests files, in its own fresh temporary folder.
        if (Environment.GetEnvironmentVariable("NETBALL_REPLAY_OUTPUT") is { Length: > 0 } folder)
        {
            var path = Path.Combine(folder, incomplete ? "incomplete.json" : "complete.json");
            await using var output = File.Open(path, FileMode.CreateNew, FileAccess.Write);
            await output.WriteAsync(after);
        }
    }

    [Fact]
    public async Task MissingAdvancedRowCannotExcuseADisputedFinal()
    {
        var (scores, games) = DeskDemo.Fixture(Edition, true);
        scores[1] = scores[1] with { Away = 106 };
        var snapshot = await Ingest(scores, games);
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [snapshot]));
    }

    [Fact]
    public async Task AGapInGameTwoCannotHideATiedFinalInGameThree()
    {
        var (scores, games) = DeskDemo.Fixture(Edition, true);
        scores[2] = scores[2] with { Home = 109 };
        games[2].PlayerGameStats.Single(p => p.PlayerId == 50).Points++;
        var snapshot = await Ingest(scores, games);
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [snapshot]));
    }

    [Fact]
    public void UnknownOrAmbiguousSourcesCannotProveAnIssue()
    {
        var (scores, games) = DeskDemo.Fixture(Edition);
        var source = new DailyExample.Snapshot(Edition.AddDays(-1), games[0].IngestedAt, scores, games);
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [source, source]));
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [source with { Scores = [] }]));
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [source with { Games = games[..2] }]));
        Assert.Throws<InvalidDataException>(() => DailyExample.Replay(Edition, [source with { ProviderDate = Edition }]));
    }

    private static async Task<DailyExample.Snapshot> Ingest(FinalScore[] scores, Game[] games)
    {
        // The worker upserts mutable rows. Give each historical snapshot a separate database.
        var day = DateOnly.FromDateTime(games.Select(g => g.Date).Distinct().Single());
        var retrieved = games.Select(g => g.IngestedAt).Distinct().Single();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        using var http = new HttpClient();
        var job = new SyncBoxScoresJob(new FixtureClient(http, games), db, NullLogger<SyncBoxScoresJob>.Instance);
        await job.RunAsync(day);
        db.ChangeTracker.Clear();

        var stored = await db.Games.AsNoTracking().AsSplitQuery()
            .Include(g => g.HomeTeam).Include(g => g.VisitorTeam)
            .Include(g => g.PlayerGameStats).ThenInclude(p => p.Player)
            .Include(g => g.PlayerGameAdvanced)
            .OrderByDescending(g => g.Id).ToArrayAsync();
        var keys = await db.SyncStates.Select(s => s.Key).ToListAsync();
        Assert.Equal(3, stored.Length);
        Assert.Equal(30, stored.Sum(g => g.PlayerGameStats.Count));
        Assert.Equal(games.Sum(g => g.PlayerGameAdvanced.Count), stored.Sum(g => g.PlayerGameAdvanced.Count));
        foreach (var game in games)
        {
            var complete = game.PlayerGameAdvanced.Count == game.PlayerGameStats.Count;
            Assert.Equal(complete, keys.Contains("boxscore_" + game.Id));
            Assert.Equal(!complete, keys.Contains("boxscore_retry_" + game.Id));
        }
        return new(day, retrieved, scores, stored);
    }

    // Adapt the same DeskDemo rows to the worker's typed provider boundary. The scoreboard
    // is deliberately absent here, so it cannot become its own confirming evidence.
    private sealed class FixtureClient(HttpClient http, Game[] games)
        : NbaStatsClient(http, NullLogger<NbaStatsClient>.Instance)
    {
        public override Task<T?> GetAsync<T>(string endpoint, Dictionary<string, string>? parameters = null,
            CancellationToken ct = default) where T : default
        {
            if (endpoint == "leaguegamefinder")
            {
                var finder = new LeagueGameFinderResponse
                {
                    ResultSets = [new GameFinderResultSet
                    {
                        Headers = ["GAME_ID", "GAME_DATE"],
                        RowSet = games.Select(g => new List<JsonElement>
                            { JsonSerializer.SerializeToElement(g.Id), JsonSerializer.SerializeToElement(DateOnly.FromDateTime(g.Date)) })
                            .ToList()
                    }]
                };
                return Task.FromResult((T?)(object)finder);
            }

            var game = games.Single(g => g.Id == parameters!["GameID"]);
            TraditionalTeam Traditional(int id, Team team) => new()
            {
                TeamId = id, TeamTricode = team.Abbreviation,
                Players = game.PlayerGameStats.Where(p => p.TeamId == id).Reverse().Select(p => new TraditionalPlayer
                {
                    PersonId = p.PlayerId, FirstName = p.Player.FirstName, FamilyName = p.Player.LastName,
                    Statistics = new() { Minutes = FormattableString.Invariant($"{p.Minutes:00}:00"), Points = p.Points }
                }).ToList()
            };
            AdvancedTeam Advanced(int id) => new()
            {
                TeamId = id,
                Players = game.PlayerGameAdvanced.Where(p => p.TeamId == id)
                    .Select(p => new AdvancedPlayer { PersonId = p.PlayerId, Statistics = new() }).ToList()
            };
            object response = endpoint switch
            {
                "boxscoretraditionalv3" => new BoxScoreTraditionalV3Response
                {
                    BoxScoreTraditional = new()
                    {
                        GameId = game.Id, HomeTeamId = game.HomeTeamId, AwayTeamId = game.VisitorTeamId,
                        HomeTeam = Traditional(game.HomeTeamId, game.HomeTeam),
                        AwayTeam = Traditional(game.VisitorTeamId, game.VisitorTeam)
                    }
                },
                "boxscoreadvancedv3" => new BoxScoreAdvancedV3Response
                {
                    BoxScoreAdvanced = new()
                    {
                        GameId = game.Id, HomeTeamId = game.HomeTeamId, AwayTeamId = game.VisitorTeamId,
                        HomeTeam = Advanced(game.HomeTeamId), AwayTeam = Advanced(game.VisitorTeamId)
                    }
                },
                _ => throw new InvalidOperationException(endpoint)
            };
            return Task.FromResult((T?)response);
        }
    }
}
