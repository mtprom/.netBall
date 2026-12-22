using AutoMapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Queries;
using NbaDashboard.Infrastructure.Data;

namespace NbaDashboard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class TeamsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IMapper _mapper;
    private readonly IMemoryCache _cache;
    private readonly ILogger<TeamsController> _logger;

    public TeamsController(AppDbContext db, IMapper mapper, IMemoryCache cache, ILogger<TeamsController> logger)
    {
        _db = db;
        _mapper = mapper;
        _cache = cache;
        _logger = logger;
    }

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
        if (_cache.TryGetValue(cacheKey, out TeamRecentDto? cached))
            return Ok(cached);

        try
        {
            if (!await _db.Teams.AnyAsync(t => t.Id == teamId, ct))
                return NotFound();

            var games = await StoredGames.Finals(_db)
                .Where(g => g.Season.Year == seasonYear
                    && (g.HomeTeamId == teamId || g.VisitorTeamId == teamId))
                .OrderByDescending(g => g.Date).ThenByDescending(g => g.Id)
                .Take(limit)
                .ToListAsync(ct);

            var result = new TeamRecentDto
            {
                TeamId = teamId,
                SeasonYear = seasonYear,
                Games = await StoredGames.ToResultsAsync(_db, games, ct),
            };
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load recent games for team {TeamId}", teamId);
            return StatusCode(500, new { error = "Failed to load recent games" });
        }
    }

    /// <summary>
    /// GET /api/teams/season-averages?teamIds=1610612738,1610612747
    /// Averages for this regular season, one row per known team.
    /// </summary>
    [HttpGet("season-averages")]
    public async Task<ActionResult<List<TeamSeasonAveragesDto>>> GetSeasonAverages([FromQuery] string? teamIds, CancellationToken ct)
    {
        var ids = new SortedSet<int>();
        foreach (var part in (teamIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out var id))
                return BadRequest(new { error = "teamIds must be comma-separated numbers" });
            ids.Add(id);
        }
        if (ids.Count is 0 or > 30)
            return BadRequest(new { error = "teamIds must name 1 to 30 teams" });

        var seasonYear = StoredGames.CurrentSeasonYear();
        var cacheKey = $"team_averages_{seasonYear}_{string.Join('_', ids)}";
        if (_cache.TryGetValue(cacheKey, out List<TeamSeasonAveragesDto>? cached))
            return Ok(cached);

        try
        {
            var known = await _db.Teams.Where(t => ids.Contains(t.Id)).OrderBy(t => t.Id).Select(t => t.Id).ToListAsync(ct);
            var (games, totals) = await StoredGames.SeasonAsync(_db, known, seasonYear, ct);

            var today = StoredGames.TodayEastern();
            var first = games.Count == 0 ? today : DateOnly.FromDateTime(games.Min(g => g.Date));
            var scoreboards = await _db.CachedScoreboards.AsNoTracking()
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
                var stored = DateOnly.FromDateTime(games.Where(g => g.HomeTeamId == teamId || g.VisitorTeamId == teamId).Max(g => g.Date));
                row.LastPlayed = StoredGames.LastPlayed(teamId, stored, today, listings) is { } day ? StoredGames.Day(day) : null;
                return row;
            }).ToList();

            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load team season averages");
            return StatusCode(500, new { error = "Failed to load team season averages" });
        }
    }

    [HttpGet("{teamId:int}/matchup/{opponentId:int}")]
    public async Task<ActionResult<MatchupHistoryDto>> GetMatchupHistory(
        int teamId, int opponentId, CancellationToken ct)
    {
        var cacheKey = $"matchup_{teamId}_{opponentId}";
        if (_cache.TryGetValue(cacheKey, out MatchupHistoryDto? cached))
            return Ok(cached);

        try
        {
            var team = await _db.Teams.FindAsync([teamId], ct);
            var opponent = await _db.Teams.FindAsync([opponentId], ct);
            if (team == null || opponent == null)
                return NotFound();

            var games = await _db.Games
                .Where(g => g.Status == "Final"
                    && ((g.HomeTeamId == teamId && g.VisitorTeamId == opponentId)
                        || (g.HomeTeamId == opponentId && g.VisitorTeamId == teamId)))
                .OrderByDescending(g => g.Date)
                .Take(5)
                .Include(g => g.HomeTeam)
                .Include(g => g.VisitorTeam)
                .Include(g => g.PlayerGameStats)
                    .ThenInclude(s => s.Player)
                .AsSplitQuery()
                .ToListAsync(ct);

            var matchupGames = games.Select(g => new MatchupGameDto
            {
                Game = _mapper.Map<GameDto>(g),
                HomeTeam = _mapper.Map<TeamDto>(g.HomeTeam),
                VisitorTeam = _mapper.Map<TeamDto>(g.VisitorTeam),
                HomePlayerStats = g.PlayerGameStats
                    .Where(s => s.TeamId == g.HomeTeamId)
                    .Select(s => _mapper.Map<PlayerGameStatsDto>(s))
                    .OrderByDescending(s => s.Minutes)
                    .ToList(),
                VisitorPlayerStats = g.PlayerGameStats
                    .Where(s => s.TeamId == g.VisitorTeamId)
                    .Select(s => _mapper.Map<PlayerGameStatsDto>(s))
                    .OrderByDescending(s => s.Minutes)
                    .ToList(),
            }).ToList();

            int teamWins = games.Count(g =>
                (g.HomeTeamId == teamId && g.HomeScore > g.VisitorScore) ||
                (g.VisitorTeamId == teamId && g.VisitorScore > g.HomeScore));

            var result = new MatchupHistoryDto
            {
                Team = _mapper.Map<TeamDto>(team),
                Opponent = _mapper.Map<TeamDto>(opponent),
                Games = matchupGames,
                TeamWins = teamWins,
                OpponentWins = games.Count - teamWins,
            };

            _cache.Set(cacheKey, result, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(4),
            });

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load matchup history for teams {TeamId} vs {OpponentId}", teamId, opponentId);
            return StatusCode(500, new { error = "Failed to load matchup history" });
        }
    }
}
