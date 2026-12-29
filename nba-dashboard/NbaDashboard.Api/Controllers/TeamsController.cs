using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Queries;
using NbaDashboard.Infrastructure.Data;

namespace NbaDashboard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TeamsController(AppDbContext db, IMemoryCache cache) : ControllerBase
{
    /// <summary>
    /// GET /api/teams/1610612738/recent?limit=9
    /// The team's latest stored finals this season, newest first.
    /// </summary>
    [HttpGet("{teamId:int}/recent")]
    public async Task<ActionResult<TeamRecentDto>> GetRecent(int teamId, [FromQuery] int limit = 9, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 82);
        var seasonYear = StoredGames.CurrentSeasonYear();
        var cacheKey = $"team_recent_{teamId}_{seasonYear}_{limit}";
        if (cache.TryGetValue(cacheKey, out TeamRecentDto? cached))
            return Ok(cached);

        if (!await db.Teams.AnyAsync(t => t.Id == teamId, ct))
            return NotFound();

        var games = await StoredGames.Finals(db)
            .Where(g => g.Season.Year == seasonYear
                && (g.HomeTeamId == teamId || g.VisitorTeamId == teamId))
            .OrderByDescending(g => g.Date).ThenByDescending(g => g.Id)
            .Take(limit)
            .Scores().ToListAsync(ct);

        var result = new TeamRecentDto
        {
            TeamId = teamId,
            SeasonYear = seasonYear,
            Games = await StoredGames.ToResultsAsync(db, games, ct),
        };
        cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result);
    }

    /// <summary>
    /// GET /api/teams/season-averages?teamIds=1610612738,1610612747
    /// Averages for this regular season, one row per known team.
    /// </summary>
    [HttpGet("season-averages")]
    public async Task<ActionResult<List<TeamSeasonAveragesDto>>> GetSeasonAverages([FromQuery] string? teamIds, CancellationToken ct)
    {
        if (PublicInput.TeamIds(teamIds, out var error) is not { } ids)
            return BadRequest(new { error });

        var seasonYear = StoredGames.CurrentSeasonYear();
        // One entry for the whole league. An entry per combination of teams would have no useful limit.
        var cacheKey = $"team_averages_{seasonYear}";
        if (cache.TryGetValue(cacheKey, out List<TeamSeasonAveragesDto>? cached))
            return Ok(cached!.Where(row => ids.Contains(row.TeamId)).ToList());

        var known = await db.Teams.OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(ct);
        var (games, totals) = await StoredGames.SeasonAsync(db, known, seasonYear, ct);

        var today = StoredGames.TodayEastern();
        var first = games.Count == 0 ? today : DateOnly.FromDateTime(games.Min(g => g.Date));
        var scoreboards = await db.CachedScoreboards.AsNoTracking()
            .Where(c => c.Date > first && c.Date < today)
            .ToListAsync(ct);
        var listings = scoreboards
            .Select(c => (c.Date, Games: StoredGames.ListedGames(c)))
            .Where(c => c.Games != null)
            .ToDictionary(c => c.Date, c => c.Games!);

        var result = known.Select(teamId =>
        {
            var row = StoredGames.AveragesFor(teamId, games, totals);
            if (row.GamesPlayed == 0) return row;
            var stored = DateOnly.FromDateTime(games.Where(g => g.Involves(teamId)).Max(g => g.Date));
            row.LastPlayed = StoredGames.LastPlayed(teamId, stored, today, listings) is { } day ? StoredGames.Day(day) : null;
            return row;
        }).ToList();

        cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result.Where(row => ids.Contains(row.TeamId)).ToList());
    }

    [HttpGet("{teamId:int}/matchup/{opponentId:int}")]
    public async Task<ActionResult<MatchupHistoryDto>> GetMatchupHistory(
        int teamId, int opponentId, CancellationToken ct)
    {
        var cacheKey = $"matchup_{teamId}_{opponentId}";
        if (cache.TryGetValue(cacheKey, out MatchupHistoryDto? cached))
            return Ok(cached);

        var team = await db.Teams.FindAsync([teamId], ct);
        var opponent = await db.Teams.FindAsync([opponentId], ct);
        if (team == null || opponent == null)
            return NotFound();

        var games = await StoredGames.Finals(db)
            .Where(g => (g.HomeTeamId == teamId && g.VisitorTeamId == opponentId)
                || (g.HomeTeamId == opponentId && g.VisitorTeamId == teamId))
            .OrderByDescending(g => g.Date).ThenByDescending(g => g.Id)
            .Take(5)
            .Include(g => g.HomeTeam)
            .Include(g => g.VisitorTeam)
            .Include(g => g.PlayerGameStats)
                .ThenInclude(s => s.Player)
            .AsSplitQuery()
            .ToListAsync(ct);

        var matchupGames = games.Select(g => new MatchupGameDto
        {
            Game = g.ToDto(),
            HomeTeam = g.HomeTeam.ToDto(),
            VisitorTeam = g.VisitorTeam.ToDto(),
            HomePlayerStats = g.PlayerGameStats
                .Where(s => s.TeamId == g.HomeTeamId)
                .Select(s => s.ToDto())
                .OrderByDescending(s => s.Minutes)
                .ToList(),
            VisitorPlayerStats = g.PlayerGameStats
                .Where(s => s.TeamId == g.VisitorTeamId)
                .Select(s => s.ToDto())
                .OrderByDescending(s => s.Minutes)
                .ToList(),
        }).ToList();

        int teamWins = games.Count(g =>
            (g.HomeTeamId == teamId && g.HomeScore > g.VisitorScore) ||
            (g.VisitorTeamId == teamId && g.VisitorScore > g.HomeScore));

        var result = new MatchupHistoryDto
        {
            Team = team.ToDto(),
            Opponent = opponent.ToDto(),
            Games = matchupGames,
            TeamWins = teamWins,
            OpponentWins = games.Count - teamWins,
        };

        cache.Set(cacheKey, result, TimeSpan.FromHours(4));

        return Ok(result);
    }
}
