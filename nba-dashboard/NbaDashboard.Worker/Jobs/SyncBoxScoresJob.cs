using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Worker.Jobs;

public class SyncBoxScoresJob
{
    private const int RollingRecentDays = 3;
    private readonly NbaStatsClient _nba;
    private readonly AppDbContext _db;
    private readonly ILogger<SyncBoxScoresJob> _logger;

    public SyncBoxScoresJob(NbaStatsClient nba, AppDbContext db, ILogger<SyncBoxScoresJob> logger)
    {
        _nba = nba;
        _db = db;
        _logger = logger;
    }

    public async Task RunAsync(DateOnly? targetDate = null, CancellationToken ct = default)
    {
        if (targetDate.HasValue)
        {
            await RunForDateAsync(targetDate.Value, refresh: false, ct);
            return;
        }

        // Eastern days. In the evening "yesterday" in UTC is a day whose games are still being played.
        var today = NbaCalendar.Today();
        var dates = Enumerable.Range(1, RollingRecentDays).Select(offset => today.AddDays(-offset)).ToList();

        _logger.LogInformation("SyncBoxScoresJob starting rolling sweep for {Count} completed dates", dates.Count);

        foreach (var date in dates)
        {
            ct.ThrowIfCancellationRequested();
            await RunForDateAsync(date, refresh: false, ct);
        }

        _logger.LogInformation("SyncBoxScoresJob complete for rolling sweep");
    }

    // Downloads a whole night again and saves any correction, even to games that look complete.
    public Task RefreshAsync(DateOnly date, CancellationToken ct = default) => RunForDateAsync(date, refresh: true, ct);

    // Compare with the provider even when a completed-season cursor exists. No writes.
    public async Task<SeasonCoverageAudit> InspectSeasonAsync(int seasonStartYear, CancellationToken ct = default)
    {
        var games = await GetSeasonGamesAsync(seasonStartYear, ct);
        var label = NbaCalendar.SeasonLabel(seasonStartYear);
        return await AuditSeasonCoverageAsync(label, games.Select(g => g.GameId).ToList(), ct);
    }

    public async Task<SeasonCoverageAudit> RunForSeasonAsync(int seasonStartYear, CancellationToken ct = default)
    {
        var seasonStr = NbaCalendar.SeasonLabel(seasonStartYear);
        _logger.LogInformation("Fetching all games for season {Season}", seasonStr);

        var games = await GetSeasonGamesAsync(seasonStartYear, ct);
        if (games.Count == 0)
        {
            _logger.LogInformation("No games found for season {Season}", seasonStr);
            return new SeasonCoverageAudit(seasonStr, 0, 0, 0, 0, 0);
        }

        _logger.LogInformation("Found {Count} unique games for season {Season}", games.Count, seasonStr);

        var season = await UpsertSeasonAsync(seasonStartYear, ct);
        int processed = 0;

        foreach (var (gameId, date) in games)
        {
            ct.ThrowIfCancellationRequested();

            if (await IsGameAlreadyCompleteAsync(gameId, ct))
            {
                continue;
            }

            var result = await ProcessGameAsync(gameId, season, date, ct);
            if (result.IsComplete)
                processed++;

            _logger.LogInformation("Processed {GameId} ({Processed}/{Total}) status={Status}",
                gameId, processed, games.Count, result.Status);
        }

        var audit = await AuditSeasonCoverageAsync(seasonStr, games.Select(g => g.GameId).ToList(), ct);
        _logger.LogInformation(
            "Season {Season} coverage audit: complete={Complete} incomplete={Incomplete} missing={Missing} orphanedSync={OrphanedSync} minutesShort={MinutesShort}/{Expected}",
            seasonStr, audit.CompleteGames, audit.IncompleteGames, audit.MissingGames, audit.OrphanedSyncStates, audit.MinutesShortGames, audit.ExpectedGames);
        return audit;
    }

    private async Task<Season> UpsertSeasonAsync(int year, CancellationToken ct)
    {
        var season = await _db.Seasons.FirstOrDefaultAsync(s => s.Year == year, ct);
        if (season == null)
        {
            season = new Season { Year = year };
            _db.Seasons.Add(season);
            await _db.SaveChangesAsync(ct);
        }
        return season;
    }

    private async Task UpsertTeamAsync(int id, string city, string name, string tricode, CancellationToken ct)
    {
        city ??= "";
        name ??= "";
        tricode ??= "";

        var team = await _db.Teams.FindAsync([id], ct);
        if (team == null)
        {
            _db.Teams.Add(new Team
            {
                Id           = id,
                City         = city,
                Name         = name,
                FullName     = $"{city} {name}".Trim(),
                Abbreviation = tricode,
                UpdatedAt    = DateTime.UtcNow,
            });
        }
        else
        {
            // Only update name/city if standings hasn't set the canonical identity yet
            if (string.IsNullOrEmpty(team.Conference))
            {
                if (!string.IsNullOrEmpty(tricode)) team.Abbreviation = tricode;
                if (!string.IsNullOrEmpty(name)) { team.Name = name; team.FullName = $"{city} {name}".Trim(); }
                if (!string.IsNullOrEmpty(city)) team.City = city;
            }
            team.UpdatedAt    = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task UpsertPlayerAsync(int id, string firstName, string familyName,
        string position, string jerseyNum, int teamId, DateOnly gameDate, CancellationToken ct)
    {
        firstName ??= "";
        familyName ??= "";
        position ??= "";
        jerseyNum ??= "";

        var player = await _db.Players.FindAsync([id], ct);
        if (player == null)
        {
            _db.Players.Add(new Player
            {
                Id           = id,
                FirstName    = firstName,
                LastName     = familyName,
                Position     = position,
                JerseyNumber = jerseyNum,
                TeamId       = teamId,
                IsActive     = true,
                UpdatedAt    = DateTime.UtcNow,
            });
        }
        else
        {
            // A backfill starts with the newest game, so an older box score must not undo a trade.
            var played = gameDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            if (!await _db.PlayerGameStats.AnyAsync(s => s.PlayerId == id && s.Game.Date > played, ct))
            {
                player.TeamId = teamId;
                if (!string.IsNullOrEmpty(position)) player.Position = position;
                if (!string.IsNullOrEmpty(jerseyNum)) player.JerseyNumber = jerseyNum;
            }
            else
            {
                if (string.IsNullOrEmpty(player.Position)) player.Position = position;
                if (string.IsNullOrEmpty(player.JerseyNumber)) player.JerseyNumber = jerseyNum;
            }
            player.UpdatedAt    = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task RunForDateAsync(DateOnly date, bool refresh, CancellationToken ct)
    {
        var dateStr = date.ToString("yyyy-MM-dd");
        _logger.LogInformation("SyncBoxScoresJob starting for {Date}", dateStr);

        var games = await GetGamesForDateAsync(date, ct);
        if (games.Count == 0)
        {
            _logger.LogInformation("No games found for {Date}", dateStr);
            return;
        }

        _logger.LogInformation("Found {Count} games for {Date}", games.Count, dateStr);

        int completed = 0;
        int incomplete = 0;
        // What is missing comes first, so a slow provider can't spend the time on games already stored.
        var done = new HashSet<string>();
        foreach (var (gameId, _) in games)
            if (await IsGameAlreadyCompleteAsync(gameId, ct)) done.Add(gameId);
        foreach (var (gameId, gameDate) in games.OrderBy(g => done.Contains(g.GameId)))
        {
            ct.ThrowIfCancellationRequested();

            var season = await UpsertSeasonAsync(SeasonStartYearForDate(gameDate), ct);
            if (!refresh && done.Contains(gameId))
            {
                completed++;
                continue;
            }

            var result = await ProcessGameAsync(gameId, season, gameDate, ct);
            if (result.IsComplete)
                completed++;
            else
                incomplete++;
        }

        var audit = await AuditSeasonCoverageAsync(SeasonStringForDate(date), games.Select(g => g.GameId).ToList(), ct);
        _logger.LogInformation(
            "SyncBoxScoresJob complete for {Date}: complete={Complete} incomplete={Incomplete} missing={Missing} orphanedSync={OrphanedSync} minutesShort={MinutesShort}",
            dateStr, audit.CompleteGames, incomplete, audit.MissingGames, audit.OrphanedSyncStates, audit.MinutesShortGames);
    }

    // Converts a date to NBA season string e.g. date in 2024-25 season → "2024-25"
    private static string SeasonStringForDate(DateOnly date)
    {
        // NBA season starts in October; if month < 7 we're still in prior year's season
        int startYear = SeasonStartYearForDate(date);
        return NbaCalendar.SeasonLabel(startYear);
    }

    private static int SeasonStartYearForDate(DateOnly date)
        => NbaCalendar.SeasonOf(date);

    private async Task<List<(string GameId, DateOnly Date)>> GetGamesForDateAsync(DateOnly date, CancellationToken ct)
    {
        var dateStr = date.ToString("yyyy-MM-dd");
        var finderResp = await _nba.GetAsync<LeagueGameFinderResponse>(
            "leaguegamefinder",
            new Dictionary<string, string>
            {
                ["LeagueID"] = "00",
                ["Season"] = SeasonStringForDate(date),
                ["SeasonType"] = "Regular Season",
                ["DateFrom"] = dateStr,
                ["DateTo"] = dateStr,
            },
            ct);

        var resultSet = finderResp?.ResultSets?.FirstOrDefault();
        if (resultSet == null || resultSet.RowSet.Count == 0)
            return [];

        return ParseGameRows(resultSet);
    }

    private async Task<List<(string GameId, DateOnly Date)>> GetSeasonGamesAsync(int seasonStartYear, CancellationToken ct)
    {
        var seasonStr = NbaCalendar.SeasonLabel(seasonStartYear);
        var finderResp = await _nba.GetAsync<LeagueGameFinderResponse>(
            "leaguegamefinder",
            new Dictionary<string, string>
            {
                ["LeagueID"] = "00",
                ["Season"] = seasonStr,
                ["SeasonType"] = "Regular Season",
            },
            ct);

        var resultSet = finderResp?.ResultSets?.FirstOrDefault();
        if (resultSet == null || resultSet.RowSet.Count == 0)
            return [];

        return ParseGameRows(resultSet)
            .OrderByDescending(g => g.Date)
            .ToList();
    }

    private static List<(string GameId, DateOnly Date)> ParseGameRows(GameFinderResultSet resultSet)
    {
        var headers = resultSet.Headers;
        int gameIdIdx = headers.IndexOf("GAME_ID");
        int gameDateIdx = headers.IndexOf("GAME_DATE");

        return resultSet.RowSet
            .GroupBy(row => row[gameIdIdx].GetString()!)
            .Select(g => (
                GameId: g.Key,
                Date: DateOnly.Parse(g.First()[gameDateIdx].GetString()!)
            ))
            .ToList();
    }

    private async Task<GameSyncResult> ProcessGameAsync(string gameId, Season season, DateOnly date, CancellationToken ct)
    {
        try
        {
            var result = await SyncGameAsync(gameId, season, date, ct);
            if (result.IsSuccessful && await HasCompleteCoverageAsync(gameId, ct))
            {
                await MarkGameCompleteAsync(gameId, ct);
                return new GameSyncResult(true, "complete", null);
            }

            var reason = result.FailureReason ?? "coverage_incomplete";
            await MarkGameIncompleteAsync(gameId, reason, ct);
            return new GameSyncResult(false, "incomplete", reason);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to sync game {GameId}", gameId);
            await MarkGameIncompleteAsync(gameId, $"exception:{ex.GetType().Name}", ct);
            return new GameSyncResult(false, "failed", ex.Message);
        }
    }

    private async Task<GameSyncAttempt> SyncGameAsync(string gameId, Season season, DateOnly date, CancellationToken ct)
    {
        _logger.LogInformation("Syncing game {GameId}", gameId);

        var tradResp = await _nba.GetAsync<BoxScoreTraditionalV3Response>(
            "boxscoretraditionalv3",
            new Dictionary<string, string> { ["GameID"] = gameId },
            ct);

        var trad = tradResp?.BoxScoreTraditional;
        // Before a game starts the NBA lists both rosters with no points. That is not a box score, and
        // saving it would hide the real one.
        if (trad == null || trad.HomeTeam.Players.Sum(p => p.Statistics.Points) == 0 || trad.AwayTeam.Players.Sum(p => p.Statistics.Points) == 0)
        {
            _logger.LogWarning("No traditional data for {GameId}", gameId);
            return new GameSyncAttempt(false, "missing_traditional");
        }

        await UpsertTeamAsync(trad.HomeTeam.TeamId, trad.HomeTeam.TeamCity,
            trad.HomeTeam.TeamName, trad.HomeTeam.TeamTricode, ct);
        await UpsertTeamAsync(trad.AwayTeam.TeamId, trad.AwayTeam.TeamCity,
            trad.AwayTeam.TeamName, trad.AwayTeam.TeamTricode, ct);

        foreach (var p in trad.HomeTeam.Players)
            await UpsertPlayerAsync(p.PersonId, p.FirstName, p.FamilyName,
                p.Position, p.JerseyNum, trad.HomeTeam.TeamId, date, ct);
        foreach (var p in trad.AwayTeam.Players)
            await UpsertPlayerAsync(p.PersonId, p.FirstName, p.FamilyName,
                p.Position, p.JerseyNum, trad.AwayTeam.TeamId, date, ct);

        var homeScore = trad.HomeTeam.Players.Sum(p => p.Statistics.Points);
        var awayScore = trad.AwayTeam.Players.Sum(p => p.Statistics.Points);

        var game = await _db.Games.FindAsync([gameId], ct);
        if (game == null)
        {
            game = new Game
            {
                Id = gameId,
                SeasonId = season.Id,
                Date = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Status = "Final",
                HomeTeamId = trad.HomeTeamId,
                VisitorTeamId = trad.AwayTeamId,
                HomeScore = homeScore,
                VisitorScore = awayScore,
            };
            _db.Games.Add(game);
        }
        else
        {
            game.HomeScore = homeScore;
            game.VisitorScore = awayScore;
            game.Status = "Final";
        }
        await _db.SaveChangesAsync(ct);

        var allTradPlayers = trad.HomeTeam.Players
            .Select(p => (player: p, teamId: trad.HomeTeam.TeamId))
            .Concat(trad.AwayTeam.Players.Select(p => (player: p, teamId: trad.AwayTeam.TeamId)))
            .DistinctBy(x => x.player.PersonId).ToList();
        // A correction can move a line to another player. The old one would keep its points.
        var listed = allTradPlayers.Select(x => x.player.PersonId).ToList();
        _db.PlayerGameStats.RemoveRange(await _db.PlayerGameStats.Where(x => x.GameId == gameId && !listed.Contains(x.PlayerId)).ToListAsync(ct));

        foreach (var (p, teamId) in allTradPlayers)
        {
            var s = p.Statistics;
            var existing = await _db.PlayerGameStats
                .FirstOrDefaultAsync(x => x.GameId == gameId && x.PlayerId == p.PersonId, ct);

            if (existing == null)
            {
                existing = new PlayerGameStats { GameId = gameId, PlayerId = p.PersonId };
                _db.PlayerGameStats.Add(existing);
            }
            existing.TeamId = teamId;
            existing.StartPosition = p.Position;
            existing.Minutes = s.MinutesDecimal();
            existing.Points = s.Points;
            existing.Rebounds = s.ReboundsTotal;
            existing.Assists = s.Assists;
            existing.Steals = s.Steals;
            existing.Blocks = s.Blocks;
            existing.Turnovers = s.Turnovers;
            existing.PersonalFouls = s.FoulsPersonal;
            existing.PlusMinus = (int)s.PlusMinusPoints;
            existing.FieldGoalsMade = s.FieldGoalsMade;
            existing.FieldGoalsAttempted = s.FieldGoalsAttempted;
            existing.FieldGoalPct = (decimal)s.FieldGoalsPercentage;
            existing.ThreePointersMade = s.ThreePointersMade;
            existing.ThreePointersAttempted = s.ThreePointersAttempted;
            existing.ThreePointPct = (decimal)s.ThreePointersPercentage;
            existing.FreeThrowsMade = s.FreeThrowsMade;
            existing.FreeThrowsAttempted = s.FreeThrowsAttempted;
            existing.FreeThrowPct = (decimal)s.FreeThrowsPercentage;
            existing.OffensiveRebounds = s.ReboundsOffensive;
            existing.DefensiveRebounds = s.ReboundsDefensive;
        }
        await _db.SaveChangesAsync(ct);

        var advResp = await _nba.GetAsync<BoxScoreAdvancedV3Response>(
            "boxscoreadvancedv3",
            new Dictionary<string, string> { ["GameID"] = gameId },
            ct);

        var adv = advResp?.BoxScoreAdvanced;
        if (adv == null)
        {
            _logger.LogWarning("No advanced data for {GameId}", gameId);
            return new GameSyncAttempt(false, "missing_advanced");
        }

        var allAdvPlayers = adv.HomeTeam.Players
            .Select(p => (player: p, teamId: adv.HomeTeam.TeamId))
            .Concat(adv.AwayTeam.Players.Select(p => (player: p, teamId: adv.AwayTeam.TeamId)))
            .DistinctBy(x => x.player.PersonId).ToList();
        var measured = allAdvPlayers.Select(x => x.player.PersonId).ToList();
        // An answer without every scorer is broken, not a correction.
        if (allTradPlayers.All(x => x.player.Statistics.Points == 0 || measured.Contains(x.player.PersonId)))
            _db.PlayerGameAdvanced.RemoveRange(await _db.PlayerGameAdvanced.Where(x => x.GameId == gameId && !measured.Contains(x.PlayerId)).ToListAsync(ct));

        foreach (var (p, teamId) in allAdvPlayers)
        {
            var s = p.Statistics;
            var existing = await _db.PlayerGameAdvanced
                .FirstOrDefaultAsync(x => x.GameId == gameId && x.PlayerId == p.PersonId, ct);

            if (existing == null)
            {
                existing = new PlayerGameAdvanced { GameId = gameId, PlayerId = p.PersonId };
                _db.PlayerGameAdvanced.Add(existing);
            }
            existing.TeamId = teamId;
            existing.Minutes = s.MinutesDecimal();
            existing.OffRating = (decimal)s.OffensiveRating;
            existing.DefRating = (decimal)s.DefensiveRating;
            existing.NetRating = (decimal)s.NetRating;
            existing.AstPct = (decimal)s.AssistPercentage;
            existing.OrebPct = (decimal)s.OffensiveReboundPercentage;
            existing.DrebPct = (decimal)s.DefensiveReboundPercentage;
            existing.RebPct = (decimal)s.ReboundPercentage;
            existing.EfgPct = (decimal)s.EffectiveFieldGoalPercentage;
            existing.TsPct = (decimal)s.TrueShootingPercentage;
            existing.UsgPct = (decimal)s.UsagePercentage;
            existing.Pace = (decimal)s.Pace;
            existing.Pie = (decimal)s.PIE;
        }
        await _db.SaveChangesAsync(ct);

        return new GameSyncAttempt(true, null);
    }

    private async Task<bool> IsGameAlreadyCompleteAsync(string gameId, CancellationToken ct)
    {
        var syncKey = BoxscoreSyncKey(gameId);
        if (!await _db.SyncStates.AnyAsync(s => s.Key == syncKey, ct))
            return false;

        if (await HasCompleteCoverageAsync(gameId, ct))
            return true;

        _logger.LogWarning("Game {GameId} has stale complete sync state but incomplete coverage; retrying", gameId);
        await MarkGameIncompleteAsync(gameId, "stale_complete_sync", ct);
        return false;
    }

    private async Task<bool> HasCompleteCoverageAsync(string gameId, CancellationToken ct)
    {
        var coverage = await ProjectCoverage(_db.Games.Where(g => g.Id == gameId)).SingleOrDefaultAsync(ct);
        return coverage?.IsComplete == true;
    }

    // Both feeds must cover the same nonempty set of players within each game, apart from those who never
    // entered, whom only the traditional feed lists in older seasons. That cannot show a player
    // missing from both, which MinutesShortAsync looks for. The rows must also add up to both stored scores,
    // which fails for a game saved before it was played and for an update that was cut short.
    private static IQueryable<GameCoverage> ProjectCoverage(IQueryable<Game> games) =>
        games.Select(g => new GameCoverage(g.Id,
            g.HomeScore > 0 && g.VisitorScore > 0
            && g.PlayerGameStats.Where(s => s.TeamId == g.HomeTeamId).Sum(s => s.Points) == g.HomeScore
            && g.PlayerGameStats.Where(s => s.TeamId == g.VisitorTeamId).Sum(s => s.Points) == g.VisitorScore
            && g.PlayerGameStats.All(s => (s.Minutes == 0 && s.Points == 0) || g.PlayerGameAdvanced.Any(a => a.PlayerId == s.PlayerId))
            && g.PlayerGameAdvanced.All(a => g.PlayerGameStats.Any(s => s.PlayerId == a.PlayerId))));

    private async Task<SeasonCoverageAudit> AuditSeasonCoverageAsync(string seasonLabel, IReadOnlyCollection<string> expectedGameIds,
        CancellationToken ct)
    {
        if (expectedGameIds.Count == 0)
            return new SeasonCoverageAudit(seasonLabel, 0, 0, 0, 0, 0);

        var gameIds = expectedGameIds.Distinct().ToList();
        var coverage = await ProjectCoverage(_db.Games.Where(g => gameIds.Contains(g.Id)))
            .ToDictionaryAsync(g => g.GameId, g => g.IsComplete, ct);

        var syncKeys = gameIds.Select(BoxscoreSyncKey).ToList();
        var syncedKeys = await _db.SyncStates
            .Where(s => syncKeys.Contains(s.Key))
            .Select(s => s.Key)
            .ToListAsync(ct);

        int complete = 0;
        int missing = 0;
        int incomplete = 0;
        int orphanedSync = 0;

        foreach (var gameId in gameIds)
        {
            var hasGame = coverage.TryGetValue(gameId, out var isComplete);
            if (isComplete)
                complete++;
            else if (!hasGame)
                missing++;
            else
                incomplete++;

            if (syncedKeys.Contains(BoxscoreSyncKey(gameId)) && !isComplete)
                orphanedSync++;
        }

        var matched = coverage.Where(g => g.Value).Select(g => g.Key).ToList();
        return new SeasonCoverageAudit(seasonLabel, gameIds.Count, complete, incomplete, missing, orphanedSync,
            await MinutesShortAsync(matched, ct));
    }

    /// <summary>
    /// Games whose stored minutes do not add up to a full game for both teams, so a player who appeared is
    /// probably missing. Reported only. Treating them as incomplete would download the same box score every night.
    /// </summary>
    private async Task<int> MinutesShortAsync(List<string> gameIds, CancellationToken ct)
    {
        var rows = await _db.PlayerGameStats.AsNoTracking()
            .Where(s => gameIds.Contains(s.GameId))
            .Select(s => new { s.GameId, Home = s.TeamId == s.Game.HomeTeamId, s.Minutes })
            .ToListAsync(ct);
        return rows.GroupBy(s => s.GameId).Count(game =>
            TeamMinutes.Overtimes(game.Where(s => s.Home).Sum(s => s.Minutes), game.Where(s => !s.Home).Sum(s => s.Minutes)) == null);
    }

    private async Task MarkGameCompleteAsync(string gameId, CancellationToken ct)
    {
        await UpsertSyncStateAsync(BoxscoreSyncKey(gameId), "done", ct);
        await RemoveSyncStateAsync(BoxscoreRetryKey(gameId), ct);
    }

    private async Task MarkGameIncompleteAsync(string gameId, string reason, CancellationToken ct)
    {
        await RemoveSyncStateAsync(BoxscoreSyncKey(gameId), ct);
        await UpsertSyncStateAsync(BoxscoreRetryKey(gameId), reason, ct);
    }

    private async Task UpsertSyncStateAsync(string key, string value, CancellationToken ct)
    {
        var existing = await _db.SyncStates.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (existing == null)
        {
            _db.SyncStates.Add(new SyncState
            {
                Key = key,
                Value = value,
                UpdatedAt = DateTime.UtcNow,
            });
        }
        else
        {
            existing.Value = value;
            existing.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
    }

    private async Task RemoveSyncStateAsync(string key, CancellationToken ct)
    {
        var existing = await _db.SyncStates.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (existing == null)
            return;

        _db.SyncStates.Remove(existing);
        await _db.SaveChangesAsync(ct);
    }

    private static string BoxscoreSyncKey(string gameId) => $"boxscore_{gameId}";
    private static string BoxscoreRetryKey(string gameId) => $"boxscore_retry_{gameId}";

    public sealed record SeasonCoverageAudit(
        string SeasonLabel,
        int ExpectedGames,
        int CompleteGames,
        int IncompleteGames,
        int MissingGames,
        int OrphanedSyncStates,
        int MinutesShortGames = 0)
    {
        /// <summary>The two feeds list the same players in every game. It does not prove either list is whole.</summary>
        public bool IsComplete => ExpectedGames > 0 && ExpectedGames == CompleteGames;
    }

    private sealed record GameSyncAttempt(bool IsSuccessful, string? FailureReason);
    private sealed record GameSyncResult(bool IsComplete, string Status, string? Detail);
    private sealed record GameCoverage(string GameId, bool IsComplete);
}
