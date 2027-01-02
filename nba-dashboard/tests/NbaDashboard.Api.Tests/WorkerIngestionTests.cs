using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;
using NbaDashboard.Worker.Jobs;

namespace NbaDashboard.Api.Tests;

public class WorkerIngestionTests
{
    [Fact]
    public async Task DeskAudit_ReportsMissingGameWithoutStartingIngestion()
    {
        using var db = CreateDbContext();
        var client = new ScriptedNbaStatsClient((endpoint, _) =>
        {
            Assert.Equal("leaguegamefinder", endpoint);
            return CreateGameFinderResponse("0022300001", "2024-10-22");
        });
        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        var audit = await job.InspectSeasonAsync(2024);
        Assert.False(audit.IsComplete);
        Assert.Equal(1, audit.MissingGames);
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.False(await db.Seasons.AnyAsync());
        Assert.False(await db.SyncStates.AnyAsync());
    }

    [Fact]
    public async Task SyncBoxScores_NullTraditional_DoesNotMarkGameDone()
    {
        using var db = CreateDbContext();
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguegamefinder" => CreateGameFinderResponse("0022300001", "2024-10-22"),
            "boxscoretraditionalv3" => null,
            _ => null,
        });

        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);

        await job.RunAsync(new DateOnly(2024, 10, 22));

        Assert.False(await db.SyncStates.AnyAsync(s => s.Key == "boxscore_0022300001"));
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == "boxscore_retry_0022300001"));
        Assert.False(await db.Games.AnyAsync(g => g.Id == "0022300001"));
    }

    [Fact]
    public async Task SyncBoxScores_NullAdvanced_LeavesRetryableIncompleteCoverage()
    {
        using var db = CreateDbContext();
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguegamefinder" => CreateGameFinderResponse("0022300002", "2024-10-23"),
            "boxscoretraditionalv3" => CreateTraditionalResponse("0022300002"),
            "boxscoreadvancedv3" => null,
            _ => null,
        });

        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);

        await job.RunAsync(new DateOnly(2024, 10, 23));

        Assert.True(await db.Games.AnyAsync(g => g.Id == "0022300002"));
        Assert.True(await db.PlayerGameStats.AnyAsync(s => s.GameId == "0022300002"));
        Assert.False(await db.PlayerGameAdvanced.AnyAsync(a => a.GameId == "0022300002"));
        Assert.False(await db.SyncStates.AnyAsync(s => s.Key == "boxscore_0022300002"));
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == "boxscore_retry_0022300002"));
    }

    [Fact]
    public async Task SyncBoxScores_FullResponses_MarkGameDoneAndPersistCoverage()
    {
        using var db = CreateDbContext();
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguegamefinder" => CreateGameFinderResponse("0022300003", "2024-10-24"),
            "boxscoretraditionalv3" => CreateTraditionalResponse("0022300003"),
            "boxscoreadvancedv3" => CreateAdvancedResponse("0022300003"),
            _ => null,
        });

        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);

        await job.RunAsync(new DateOnly(2024, 10, 24));

        Assert.True(await db.Games.AnyAsync(g => g.Id == "0022300003"));
        Assert.Equal(2, await db.PlayerGameStats.CountAsync(s => s.GameId == "0022300003"));
        Assert.Equal(2, await db.PlayerGameAdvanced.CountAsync(a => a.GameId == "0022300003"));
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == "boxscore_0022300003"));
        Assert.False(await db.SyncStates.AnyAsync(s => s.Key == "boxscore_retry_0022300003"));
    }

    [Fact]
    public async Task SyncBoxScores_RefreshSavesACorrectionThatAnOrdinaryRunSkips()
    {
        using var db = CreateDbContext();
        const string id = "0022400070";
        var date = new DateOnly(2024, 11, 24);
        var box = CreateTraditionalResponse(id);
        var advanced = CreateAdvancedResponse(id);
        var online = true;
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguegamefinder" => CreateGameFinderResponse(id, "2024-11-24"),
            "boxscoretraditionalv3" => online ? box : null,
            "boxscoreadvancedv3" => online ? advanced : null,
            _ => null,
        });
        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        await job.RunAsync(date);
        box.BoxScoreTraditional.HomeTeam.Players.Single().Statistics.Points = 27;
        advanced.BoxScoreAdvanced.HomeTeam.Players.Single().Statistics.PIE = 0.5;

        await job.RunAsync(date);
        Assert.Equal(28, (await db.Games.SingleAsync()).HomeScore);

        await job.RefreshAsync(date);
        Assert.Equal(27, (await db.Games.SingleAsync()).HomeScore);
        Assert.Equal(27, (await db.PlayerGameStats.SingleAsync(s => s.PlayerId == 1628369)).Points);
        Assert.Equal(0.5m, (await db.PlayerGameAdvanced.SingleAsync(a => a.PlayerId == 1628369)).Pie);
        Assert.Equal(2, await db.PlayerGameStats.CountAsync());
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == $"boxscore_{id}"));

        // The line moves to a teammate who was not listed before.
        db.Players.Add(new Player { Id = 99, TeamId = 1610612738 });
        await db.SaveChangesAsync();
        box.BoxScoreTraditional.HomeTeam.Players.Single().PersonId = 99;
        advanced.BoxScoreAdvanced.HomeTeam.Players.Single().PersonId = 99;
        await job.RefreshAsync(date);
        Assert.False(await db.PlayerGameStats.AnyAsync(s => s.PlayerId == 1628369));
        Assert.False(await db.PlayerGameAdvanced.AnyAsync(s => s.PlayerId == 1628369));
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == $"boxscore_{id}"));

        // An empty advanced answer must not erase what is saved.
        var full = advanced.BoxScoreAdvanced.HomeTeam.Players;
        advanced.BoxScoreAdvanced.HomeTeam.Players = [];
        await job.RefreshAsync(date);
        Assert.True(await db.PlayerGameAdvanced.AnyAsync(s => s.PlayerId == 99));
        advanced.BoxScoreAdvanced.HomeTeam.Players = full;
        await job.RefreshAsync(date);

        // An outage keeps the saved numbers but no longer vouches for them.
        online = false;
        await job.RefreshAsync(date);
        Assert.Equal(27, (await db.Games.SingleAsync()).HomeScore);
        Assert.False(await db.SyncStates.AnyAsync(s => s.Key == $"boxscore_{id}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SyncBoxScores_ARosterWithoutPointsIsNotABoxScore(bool bothTeams)
    {
        using var db = CreateDbContext();
        const string id = "0022500900";
        var box = CreateTraditionalResponse(id);
        box.BoxScoreTraditional.HomeTeam.Players.Single().Statistics.Points = 0;
        if (bothTeams) box.BoxScoreTraditional.AwayTeam.Players.Single().Statistics.Points = 0;
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguegamefinder" => CreateGameFinderResponse(id, "2026-03-07"),
            "boxscoretraditionalv3" => box,
            "boxscoreadvancedv3" => CreateAdvancedResponse(id),
            _ => null,
        });
        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        await job.RunAsync(new DateOnly(2026, 3, 7));
        Assert.Empty(db.Games);
        Assert.Empty(db.PlayerGameStats);
        Assert.Equal("missing_traditional", (await db.SyncStates.SingleAsync(s => s.Key == $"boxscore_retry_{id}")).Value);

        // A game already saved that way is found again and repaired.
        box = CreateTraditionalResponse(id);
        await job.RunAsync(new DateOnly(2026, 3, 7));
        var game = await db.Games.SingleAsync();
        game.HomeScore = game.VisitorScore = 0;
        foreach (var line in db.PlayerGameStats) line.Points = 0;
        await db.SaveChangesAsync();
        Assert.Equal(1, (await job.InspectSeasonAsync(2025)).IncompleteGames);
        await job.RunForSeasonAsync(2025);
        Assert.Equal((28, 24), (game.HomeScore, game.VisitorScore));
        Assert.Equal(1, (await job.InspectSeasonAsync(2025)).CompleteGames);
    }

    [Fact]
    public async Task SyncBoxScores_OlderGameDoesNotUndoATrade()
    {
        using var db = CreateDbContext();
        const int tatum = 1628369, celtics = 1610612738, lakers = 1610612747;
        var traded = CreateTraditionalResponse("0022400050");
        var moved = traded.BoxScoreTraditional.HomeTeam.Players.Single(p => p.PersonId == tatum);
        moved.Position = "C";
        moved.JerseyNum = "77";
        traded.BoxScoreTraditional.HomeTeam.Players.Remove(moved);
        traded.BoxScoreTraditional.AwayTeam.Players.Add(moved);
        // Boston still needs someone who scored, or this is not a finished box score.
        var stayed = CreateTraditionalResponse("0022400050").BoxScoreTraditional.HomeTeam.Players.Single();
        stayed.PersonId = 1627759;
        traded.BoxScoreTraditional.HomeTeam.Players.Add(stayed);
        var dates = new Dictionary<string, string> { ["2024-10-24"] = "0022400010", ["2024-11-20"] = "0022400050", ["2024-11-22"] = "0022400060" };
        var client = new ScriptedNbaStatsClient((endpoint, parameters) => endpoint switch
        {
            "leaguegamefinder" => CreateGameFinderResponse(dates[parameters!["DateFrom"]], parameters["DateFrom"]),
            "boxscoretraditionalv3" => parameters!["GameID"] == "0022400050" ? traded : CreateTraditionalResponse(parameters["GameID"]),
            "boxscoreadvancedv3" => CreateAdvancedResponse(parameters!["GameID"]),
            _ => null,
        });
        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);

        // The backfill order: newest first.
        await job.RunAsync(new DateOnly(2024, 11, 20));
        await job.RunAsync(new DateOnly(2024, 10, 24));
        var player = await db.Players.SingleAsync(p => p.Id == tatum);
        Assert.Equal((lakers, "C", "77"), (player.TeamId, player.Position, player.JerseyNumber));

        await job.RunAsync(new DateOnly(2024, 11, 22));
        Assert.Equal((celtics, "F", "0"), (player.TeamId, player.Position, player.JerseyNumber));
    }

    [Fact]
    public async Task HistoricalBackfill_DoesNotMarkSeasonCompleteWhenCoverageIsIncomplete()
    {
        using var db = CreateDbContext();
        var currentSeasonYear = DateTime.UtcNow.Month >= 10 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1;
        var priorSeasonYear = currentSeasonYear - 1;
        var priorSeasonLabel = $"{priorSeasonYear}-{(priorSeasonYear + 1) % 100:D2}";
        var currentSeasonLabel = $"{currentSeasonYear}-{(currentSeasonYear + 1) % 100:D2}";

        var client = new ScriptedNbaStatsClient((endpoint, parameters) =>
        {
            if (endpoint == "leaguegamefinder")
            {
                var season = parameters?["Season"];
                if (season == priorSeasonLabel)
                    return CreateGameFinderResponse("0022200999", $"{priorSeasonYear}-10-25");
                if (season == currentSeasonLabel)
                    return CreateEmptyGameFinderResponse();
            }

            return endpoint switch
            {
                "boxscoretraditionalv3" => CreateTraditionalResponse("0022200999"),
                "boxscoreadvancedv3" => null,
                _ => null,
            };
        });

        var syncJob = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NbaStats:BackfillStartDate"] = $"{priorSeasonYear}-10-01",
            })
            .Build();
        var backfill = new HistoricalBackfillJob(syncJob, db, NullLogger<HistoricalBackfillJob>.Instance, config);

        await backfill.RunAsync();

        Assert.False(await db.SyncStates.AnyAsync(s => s.Key == $"backfill_season_{priorSeasonYear}"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HistoricalBackfill_EqualPlayerCounts_RequiresMatchingIds(bool matchingIds)
    {
        using var db = CreateDbContext();
        const string gameId = "0022200999";
        const int replacementId = 9999999;
        var now = DateTime.UtcNow;
        var priorYear = (now.Month >= 10 ? now.Year : now.Year - 1) - 1;
        var advanced = CreateAdvancedResponse(gameId);
        if (!matchingIds)
        {
            // The replacement must be a known player so the advanced row can be stored.
            var away = advanced.BoxScoreAdvanced.AwayTeam;
            db.Teams.Add(new Team { Id = away.TeamId });
            db.Players.Add(new Player { Id = replacementId, TeamId = away.TeamId });
            await db.SaveChangesAsync();
            away.Players.Single().PersonId = replacementId;
        }

        var advancedRequests = 0;
        var client = new ScriptedNbaStatsClient((endpoint, parameters) =>
        {
            if (endpoint == "boxscoreadvancedv3")
            {
                advancedRequests++;
                return advanced;
            }
            return endpoint switch
            {
                "leaguegamefinder" when parameters?["Season"] == SeasonString(priorYear)
                    => CreateGameFinderResponse(gameId, $"{priorYear}-10-25"),
                "leaguegamefinder" => CreateEmptyGameFinderResponse(),
                "boxscoretraditionalv3" => CreateTraditionalResponse(gameId),
                _ => throw new InvalidOperationException(endpoint),
            };
        });
        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        var backfill = new HistoricalBackfillJob(job, db, NullLogger<HistoricalBackfillJob>.Instance,
            CreateStandingsConfig(priorYear));

        await backfill.RunAsync();
        var audit = await job.InspectSeasonAsync(priorYear);
        var states = await db.SyncStates.ToDictionaryAsync(s => s.Key, s => s.Value);

        Assert.Equal(2, await db.PlayerGameStats.CountAsync());
        Assert.Equal(2, await db.PlayerGameAdvanced.CountAsync());
        Assert.Equal(matchingIds, states.ContainsKey($"boxscore_{gameId}"));
        Assert.Equal(matchingIds ? null : "coverage_incomplete", states.GetValueOrDefault($"boxscore_retry_{gameId}"));
        Assert.Equal(matchingIds, states.ContainsKey($"backfill_season_{priorYear}"));
        Assert.Equal(matchingIds, audit.IsComplete);
        Assert.Equal(1, audit.ExpectedGames);
        Assert.Equal(matchingIds ? 1 : 0, audit.CompleteGames);
        Assert.Equal(matchingIds ? 0 : 1, audit.IncompleteGames);
        Assert.Equal(0, audit.MissingGames);

        Assert.Equal(1, advancedRequests);
        await backfill.RunAsync();
        Assert.Equal(matchingIds ? 1 : 2, advancedRequests);
        Assert.Equal(matchingIds, await db.SyncStates.AnyAsync(s => s.Key == $"backfill_season_{priorYear}"));
    }

    [Fact]
    public async Task DeskAudit_RejectsExtraAdvancedPlayersAndEmptySetsPerGame()
    {
        using var db = CreateDbContext();
        const string extra = "0022400002";
        const string empty = "0022400003";
        var finder = CreateGameFinderResponse("0022400001", "2024-10-22");
        finder.ResultSets.Single().RowSet.Add([ToJson(extra), ToJson("2024-10-24")]);
        finder.ResultSets.Single().RowSet.Add([ToJson(empty), ToJson("2024-10-26")]);
        var client = new ScriptedNbaStatsClient((endpoint, parameters) => endpoint switch
        {
            "leaguegamefinder" => finder,
            "boxscoretraditionalv3" => CreateTraditionalResponse(parameters!["GameID"]),
            "boxscoreadvancedv3" => CreateAdvancedResponse(parameters!["GameID"]),
            _ => throw new InvalidOperationException(endpoint),
        });
        var job = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        Assert.True((await job.RunForSeasonAsync(2024)).IsComplete);

        // Leave all three done markers and the first game's matching players in place.
        db.PlayerGameStats.RemoveRange(db.PlayerGameStats.Where(s =>
            s.GameId == empty || (s.GameId == extra && s.PlayerId == 2544)));
        db.PlayerGameAdvanced.RemoveRange(db.PlayerGameAdvanced.Where(a => a.GameId == empty));
        await db.SaveChangesAsync();

        var audit = await job.InspectSeasonAsync(2024);
        Assert.Equal(1, audit.CompleteGames);
        // Both feeds agree on that game, but one player a side cannot fill 240 minutes.
        Assert.Equal(1, audit.MinutesShortGames);
        foreach (var line in db.PlayerGameStats.Where(p => p.GameId == "0022400001")) line.Minutes = 240m;
        await db.SaveChangesAsync();
        Assert.Equal(0, (await job.InspectSeasonAsync(2024)).MinutesShortGames);
        Assert.Equal(2, audit.IncompleteGames);
        Assert.Equal(2, audit.OrphanedSyncStates);
    }

    [Fact]
    public async Task SyncStandings_CreatesTeamsWhenDatabaseStartsEmpty()
    {
        using var db = CreateDbContext();
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguestandingsv3" => CreateStandingsResponse(),
            "leaguedashteamstats" => CreateTeamAdvancedStatsResponse(),
            _ => null,
        });

        var job = new SyncStandingsJob(
            client,
            db,
            NullLogger<SyncStandingsJob>.Instance,
            CreateStandingsConfig());

        await job.RunAsync();

        var team = await db.Teams.FindAsync(1610612738);
        Assert.NotNull(team);
        Assert.Equal("Boston", team!.City);
        Assert.Equal("Celtics", team.Name);
        var snapshot = await db.StandingsSnapshots.SingleAsync(s => s.TeamId == 1610612738);
        Assert.Equal(115.4m, snapshot.OffRating);
        Assert.Equal(108.9m, snapshot.DefRating);
        Assert.Equal(6.5m, snapshot.NetRating);
        Assert.Equal(99.1m, snapshot.Pace);
    }

    [Fact]
    public async Task SyncStandings_MissingAdvancedHeaders_DoesNotWriteSnapshotOrCursor()
    {
        using var db = CreateDbContext();
        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguestandingsv3" => CreateStandingsResponse(),
            "leaguedashteamstats" => CreateTeamAdvancedStatsResponseMissingPace(),
            _ => null,
        });

        var job = new SyncStandingsJob(
            client,
            db,
            NullLogger<SyncStandingsJob>.Instance,
            CreateStandingsConfig());

        await job.RunAsync();

        Assert.False(await db.StandingsSnapshots.AnyAsync());
        Assert.False(await db.SyncStates.AnyAsync(s => s.Key.StartsWith("standings_")));
    }

    [Fact]
    public async Task SyncStandings_ReplaysStaleZeroSnapshotDespiteExistingCursor()
    {
        using var db = CreateDbContext();
        var currentSeasonYear = DateTime.UtcNow.Month >= 10 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1;
        var season = new Season { Id = 1, Year = currentSeasonYear };
        db.Seasons.Add(season);
        db.Teams.Add(new Team
        {
            Id = 1610612738,
            City = "Boston",
            Name = "Celtics",
            FullName = "Boston Celtics",
            Abbreviation = "BOS",
            Conference = "East",
            Division = "Atlantic",
        });

        var today = NbaCalendar.Today()
            .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        db.StandingsSnapshots.Add(new StandingsSnapshot
        {
            TeamId = 1610612738,
            SeasonId = season.Id,
            SnapshotDate = today,
            Wins = 57,
            Losses = 22,
            WinPct = 0.722m,
            ConfRank = 1,
            DivRank = 1,
            HomeRecord = "30-9",
            AwayRecord = "27-13",
            Last10 = "7-3",
            Streak = "W 1",
            OffRating = 0m,
            DefRating = 0m,
            NetRating = 0m,
            Pace = 0m,
        });
        db.SyncStates.Add(new SyncState
        {
            Key = $"standings_{currentSeasonYear}-{(currentSeasonYear + 1) % 100:D2}_{NbaCalendar.Today():yyyy-MM-dd}",
            Value = "done",
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var client = new ScriptedNbaStatsClient((endpoint, _) => endpoint switch
        {
            "leaguestandingsv3" => CreateStandingsResponse(),
            "leaguedashteamstats" => CreateTeamAdvancedStatsResponse(),
            _ => null,
        });

        var job = new SyncStandingsJob(
            client,
            db,
            NullLogger<SyncStandingsJob>.Instance,
            CreateStandingsConfig(currentSeasonYear));

        await job.RunAsync();

        var repaired = await db.StandingsSnapshots.SingleAsync(s => s.TeamId == 1610612738);
        Assert.Equal(115.4m, repaired.OffRating);
        Assert.Equal(108.9m, repaired.DefRating);
        Assert.Equal(6.5m, repaired.NetRating);
        Assert.Equal(99.1m, repaired.Pace);
    }

    [Fact]
    public async Task SyncSeasonAverages_DoesNotMarkCompletedSeasonDoneWhenRowsSkippedForMissingDependencies()
    {
        using var db = CreateDbContext();
        var currentSeasonYear = DateTime.UtcNow.Month >= 10 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1;
        var priorSeasonYear = currentSeasonYear - 1;

        var client = new ScriptedNbaStatsClient((endpoint, parameters) =>
        {
            if (endpoint != "leaguedashplayerstats")
                return null;

            var season = parameters?["Season"];
            var measureType = parameters?["MeasureType"];
            if (season != SeasonString(priorSeasonYear))
                return CreateEmptySeasonStatsResponse();

            return measureType switch
            {
                "Base" => CreateTraditionalSeasonStatsResponse(),
                "Advanced" => CreateAdvancedSeasonStatsResponse(),
                _ => null,
            };
        });

        var job = new SyncSeasonAveragesJob(
            client,
            db,
            NullLogger<SyncSeasonAveragesJob>.Instance,
            CreateStandingsConfig(priorSeasonYear));

        await job.RunAsync();

        Assert.False(await db.PlayerSeasonStats.AnyAsync());
        Assert.False(await db.SyncStates.AnyAsync(s => s.Key == $"season_avg_{priorSeasonYear}"));
    }

    [Fact]
    public async Task SyncSeasonAverages_ReplaysStaleCursorWhenCompletedSeasonHasNoRows()
    {
        using var db = CreateDbContext();
        var currentSeasonYear = DateTime.UtcNow.Month >= 10 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1;
        var priorSeasonYear = currentSeasonYear - 1;

        db.Teams.Add(new Team
        {
            Id = 1610612738,
            City = "Boston",
            Name = "Celtics",
            FullName = "Boston Celtics",
            Abbreviation = "BOS",
        });
        db.Players.Add(new Player
        {
            Id = 1628369,
            FirstName = "Jayson",
            LastName = "Tatum",
            TeamId = 1610612738,
            IsActive = true,
        });
        db.SyncStates.Add(new SyncState
        {
            Key = $"season_avg_{priorSeasonYear}",
            Value = "done",
            UpdatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        var client = new ScriptedNbaStatsClient((endpoint, parameters) =>
        {
            if (endpoint != "leaguedashplayerstats")
                return null;

            var season = parameters?["Season"];
            var measureType = parameters?["MeasureType"];
            if (season != SeasonString(priorSeasonYear))
                return CreateEmptySeasonStatsResponse();

            return measureType switch
            {
                "Base" => CreateTraditionalSeasonStatsResponse(),
                "Advanced" => CreateAdvancedSeasonStatsResponse(),
                _ => null,
            };
        });

        var job = new SyncSeasonAveragesJob(
            client,
            db,
            NullLogger<SyncSeasonAveragesJob>.Instance,
            CreateStandingsConfig(priorSeasonYear));

        await job.RunAsync();

        var stat = await db.PlayerSeasonStats.SingleAsync(s => s.PlayerId == 1628369);
        Assert.Equal(55, stat.GamesPlayed);
        Assert.Equal(27.4m, stat.PtsAvg);
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == $"season_avg_{priorSeasonYear}"));
    }

    [Fact]
    public async Task SyncSeasonAverages_SucceedsAfterBoxScoreBackfillCreatesDependencies()
    {
        using var db = CreateDbContext();
        var currentSeasonYear = DateTime.UtcNow.Month >= 10 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1;
        var priorSeasonYear = currentSeasonYear - 1;
        var priorSeasonGameDate = $"{priorSeasonYear}-10-24";

        var client = new ScriptedNbaStatsClient((endpoint, parameters) =>
        {
            if (endpoint == "leaguegamefinder")
            {
                var season = parameters?["Season"];
                return season == SeasonString(priorSeasonYear)
                    ? CreateGameFinderResponse("0022201111", priorSeasonGameDate)
                    : CreateEmptyGameFinderResponse();
            }

            return endpoint switch
            {
                "boxscoretraditionalv3" => CreateTraditionalResponse("0022201111"),
                "boxscoreadvancedv3" => CreateAdvancedResponse("0022201111"),
                "leaguedashplayerstats" => parameters?["Season"] == SeasonString(priorSeasonYear)
                    ? parameters?["MeasureType"] switch
                    {
                        "Base" => CreateTraditionalSeasonStatsResponse(),
                        "Advanced" => CreateAdvancedSeasonStatsResponse(),
                        _ => CreateEmptySeasonStatsResponse(),
                    }
                    : CreateEmptySeasonStatsResponse(),
                _ => null,
            };
        });

        var boxScoreJob = new SyncBoxScoresJob(client, db, NullLogger<SyncBoxScoresJob>.Instance);
        await boxScoreJob.RunForSeasonAsync(priorSeasonYear);

        var seasonJob = new SyncSeasonAveragesJob(
            client,
            db,
            NullLogger<SyncSeasonAveragesJob>.Instance,
            CreateStandingsConfig(priorSeasonYear));

        await seasonJob.RunAsync();

        var stat = await db.PlayerSeasonStats.SingleAsync(s => s.PlayerId == 1628369);
        Assert.Equal(priorSeasonYear, stat.Season.Year);
        Assert.Equal(0.602m, stat.TsPct);
        Assert.True(await db.SyncStates.AnyAsync(s => s.Key == $"season_avg_{priorSeasonYear}"));
    }

    private static AppDbContext CreateDbContext()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        return db;
    }

    private static LeagueGameFinderResponse CreateGameFinderResponse(string gameId, string gameDate)
    {
        return new LeagueGameFinderResponse
        {
            ResultSets =
            [
                new GameFinderResultSet
                {
                    Name = "LeagueGameFinderResults",
                    Headers = ["GAME_ID", "GAME_DATE"],
                    RowSet =
                    [
                        [ToJson(gameId), ToJson(gameDate)],
                        [ToJson(gameId), ToJson(gameDate)],
                    ],
                },
            ],
        };
    }

    private static LeagueGameFinderResponse CreateEmptyGameFinderResponse()
    {
        return new LeagueGameFinderResponse
        {
            ResultSets =
            [
                new GameFinderResultSet
                {
                    Name = "LeagueGameFinderResults",
                    Headers = ["GAME_ID", "GAME_DATE"],
                    RowSet = [],
                },
            ],
        };
    }

    private static BoxScoreTraditionalV3Response CreateTraditionalResponse(string gameId)
    {
        return new BoxScoreTraditionalV3Response
        {
            BoxScoreTraditional = new BoxScoreTraditional
            {
                GameId = gameId,
                HomeTeamId = 1610612738,
                AwayTeamId = 1610612747,
                HomeTeam = new TraditionalTeam
                {
                    TeamId = 1610612738,
                    TeamCity = "Boston",
                    TeamName = "Celtics",
                    TeamTricode = "BOS",
                    Players =
                    [
                        new TraditionalPlayer
                        {
                            PersonId = 1628369,
                            FirstName = "Jayson",
                            FamilyName = "Tatum",
                            Position = "F",
                            JerseyNum = "0",
                            Statistics = new TraditionalStatistics
                            {
                                Minutes = "35:00",
                                FieldGoalsMade = 10,
                                FieldGoalsAttempted = 20,
                                FieldGoalsPercentage = 0.5,
                                ThreePointersMade = 3,
                                ThreePointersAttempted = 8,
                                ThreePointersPercentage = 0.375,
                                FreeThrowsMade = 5,
                                FreeThrowsAttempted = 6,
                                FreeThrowsPercentage = 0.833,
                                ReboundsOffensive = 1,
                                ReboundsDefensive = 7,
                                ReboundsTotal = 8,
                                Assists = 5,
                                Steals = 1,
                                Blocks = 1,
                                Turnovers = 2,
                                FoulsPersonal = 2,
                                Points = 28,
                                PlusMinusPoints = 7,
                            },
                        },
                    ],
                },
                AwayTeam = new TraditionalTeam
                {
                    TeamId = 1610612747,
                    TeamCity = "Los Angeles",
                    TeamName = "Lakers",
                    TeamTricode = "LAL",
                    Players =
                    [
                        new TraditionalPlayer
                        {
                            PersonId = 2544,
                            FirstName = "LeBron",
                            FamilyName = "James",
                            Position = "F",
                            JerseyNum = "23",
                            Statistics = new TraditionalStatistics
                            {
                                Minutes = "34:00",
                                FieldGoalsMade = 9,
                                FieldGoalsAttempted = 18,
                                FieldGoalsPercentage = 0.5,
                                ThreePointersMade = 2,
                                ThreePointersAttempted = 6,
                                ThreePointersPercentage = 0.333,
                                FreeThrowsMade = 4,
                                FreeThrowsAttempted = 5,
                                FreeThrowsPercentage = 0.8,
                                ReboundsOffensive = 1,
                                ReboundsDefensive = 8,
                                ReboundsTotal = 9,
                                Assists = 7,
                                Steals = 1,
                                Blocks = 0,
                                Turnovers = 3,
                                FoulsPersonal = 1,
                                Points = 24,
                                PlusMinusPoints = -7,
                            },
                        },
                    ],
                },
            },
        };
    }

    private static BoxScoreAdvancedV3Response CreateAdvancedResponse(string gameId)
    {
        return new BoxScoreAdvancedV3Response
        {
            BoxScoreAdvanced = new BoxScoreAdvanced
            {
                GameId = gameId,
                HomeTeamId = 1610612738,
                AwayTeamId = 1610612747,
                HomeTeam = new AdvancedTeam
                {
                    TeamId = 1610612738,
                    Players =
                    [
                        new AdvancedPlayer
                        {
                            PersonId = 1628369,
                            Statistics = new AdvancedStatistics
                            {
                                Minutes = "35:00",
                                OffensiveRating = 118,
                                DefensiveRating = 104,
                                NetRating = 14,
                                AssistPercentage = 21,
                                OffensiveReboundPercentage = 3,
                                DefensiveReboundPercentage = 20,
                                ReboundPercentage = 12,
                                EffectiveFieldGoalPercentage = 0.575,
                                TrueShootingPercentage = 0.612,
                                UsagePercentage = 31,
                                Pace = 99,
                                PIE = 0.19,
                            },
                        },
                    ],
                },
                AwayTeam = new AdvancedTeam
                {
                    TeamId = 1610612747,
                    Players =
                    [
                        new AdvancedPlayer
                        {
                            PersonId = 2544,
                            Statistics = new AdvancedStatistics
                            {
                                Minutes = "34:00",
                                OffensiveRating = 109,
                                DefensiveRating = 118,
                                NetRating = -9,
                                AssistPercentage = 34,
                                OffensiveReboundPercentage = 2,
                                DefensiveReboundPercentage = 24,
                                ReboundPercentage = 13,
                                EffectiveFieldGoalPercentage = 0.556,
                                TrueShootingPercentage = 0.601,
                                UsagePercentage = 29,
                                Pace = 99,
                                PIE = 0.17,
                            },
                        },
                    ],
                },
            },
        };
    }

    private static LeagueStandingsV3Response CreateStandingsResponse()
    {
        return new LeagueStandingsV3Response
        {
            ResultSets =
            [
                new StandingsResultSet
                {
                    Name = "Standings",
                    Headers =
                    [
                        "TeamID", "TeamCity", "TeamName", "TeamAbbreviation", "Conference", "Division",
                        "WINS", "LOSSES", "WinPCT", "PlayoffRank", "DivisionRank", "HOME", "ROAD", "L10",
                        "strCurrentStreak"
                    ],
                    RowSet =
                    [
                        [
                            ToJson(1610612738), ToJson("Boston"), ToJson("Celtics"), ToJson("BOS"),
                            ToJson("East"), ToJson("Atlantic"), ToJson(57), ToJson(22), ToJson(0.722m),
                            ToJson(1), ToJson(1), ToJson("30-9"), ToJson("27-13"), ToJson("7-3"),
                            ToJson("W 1")
                        ],
                    ],
                },
            ],
        };
    }

    private static LeagueDashTeamStatsResponse CreateTeamAdvancedStatsResponse()
    {
        return new LeagueDashTeamStatsResponse
        {
            ResultSets =
            [
                new TeamStatsResultSet
                {
                    Name = "LeagueDashTeamStats",
                    Headers =
                    [
                        "TEAM_ID", "TEAM_NAME", "E_OFF_RATING", "OFF_RATING", "E_DEF_RATING",
                        "DEF_RATING", "E_NET_RATING", "NET_RATING", "E_PACE", "PACE"
                    ],
                    RowSet =
                    [
                        [
                            ToJson(1610612738), ToJson("Boston Celtics"), ToJson(114.8m), ToJson(115.4m),
                            ToJson(109.1m), ToJson(108.9m), ToJson(5.7m), ToJson(6.5m), ToJson(99.8m),
                            ToJson(99.1m)
                        ],
                    ],
                },
            ],
        };
    }

    private static LeagueDashTeamStatsResponse CreateTeamAdvancedStatsResponseMissingPace()
    {
        return new LeagueDashTeamStatsResponse
        {
            ResultSets =
            [
                new TeamStatsResultSet
                {
                    Name = "LeagueDashTeamStats",
                    Headers =
                    [
                        "TEAM_ID", "TEAM_NAME", "OFF_RATING", "DEF_RATING", "NET_RATING"
                    ],
                    RowSet =
                    [
                        [
                            ToJson(1610612738), ToJson("Boston Celtics"), ToJson(115.4m), ToJson(108.9m),
                            ToJson(6.5m)
                        ],
                    ],
                },
            ],
        };
    }

    private static LeagueDashPlayerStatsResponse CreateTraditionalSeasonStatsResponse()
    {
        return new LeagueDashPlayerStatsResponse
        {
            ResultSets =
            [
                new PlayerStatsResultSet
                {
                    Name = "LeagueDashPlayerStats",
                    Headers =
                    [
                        "PLAYER_ID", "TEAM_ID", "GP", "MIN", "PTS", "REB", "AST", "STL",
                        "BLK", "TOV", "FG_PCT", "FG3_PCT", "FT_PCT"
                    ],
                    RowSet =
                    [
                        [
                            ToJson(1628369), ToJson(1610612738), ToJson(55), ToJson(36.1m), ToJson(27.4m),
                            ToJson(8.2m), ToJson(5.8m), ToJson(1.1m), ToJson(0.7m), ToJson(2.9m),
                            ToJson(0.482m), ToJson(0.381m), ToJson(0.854m)
                        ],
                    ],
                },
            ],
        };
    }

    private static LeagueDashPlayerStatsResponse CreateAdvancedSeasonStatsResponse()
    {
        return new LeagueDashPlayerStatsResponse
        {
            ResultSets =
            [
                new PlayerStatsResultSet
                {
                    Name = "LeagueDashPlayerStats",
                    Headers =
                    [
                        "PLAYER_ID", "TEAM_ID", "TS_PCT", "USG_PCT", "NET_RATING", "PIE"
                    ],
                    RowSet =
                    [
                        [
                            ToJson(1628369), ToJson(1610612738), ToJson(0.602m), ToJson(30.4m),
                            ToJson(8.6m), ToJson(0.174m)
                        ],
                    ],
                },
            ],
        };
    }

    private static LeagueDashPlayerStatsResponse CreateEmptySeasonStatsResponse()
    {
        return new LeagueDashPlayerStatsResponse
        {
            ResultSets =
            [
                new PlayerStatsResultSet
                {
                    Name = "LeagueDashPlayerStats",
                    Headers = [],
                    RowSet = [],
                },
            ],
        };
    }

    private static IConfiguration CreateStandingsConfig(int? backfillStartYear = null)
    {
        var effectiveStartYear = backfillStartYear
            ?? (DateTime.UtcNow.Month >= 10 ? DateTime.UtcNow.Year : DateTime.UtcNow.Year - 1);

        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["NbaStats:BackfillStartDate"] = $"{effectiveStartYear}-10-01",
            })
            .Build();
    }

    private static string SeasonString(int year) =>
        $"{year}-{(year + 1) % 100:D2}";

    private static JsonElement ToJson<T>(T value) => JsonSerializer.SerializeToElement(value);

    private sealed class ScriptedNbaStatsClient : NbaStatsClient
    {
        private readonly Func<string, Dictionary<string, string>?, object?> _handler;

        public ScriptedNbaStatsClient(Func<string, Dictionary<string, string>?, object?> handler)
            : base(new HttpClient(), NullLogger<NbaStatsClient>.Instance)
        {
            _handler = handler;
        }

        public override Task<T?> GetAsync<T>(string endpoint, Dictionary<string, string>? parameters = null,
            CancellationToken ct = default) where T : default
        {
            return Task.FromResult((T?)_handler(endpoint, parameters));
        }
    }
}
