using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Live;
using NbaDashboard.Api.Queries;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;
using NbaDashboard.Infrastructure.NbaStats;
using NbaDashboard.Infrastructure.NbaStats.Models;

namespace NbaDashboard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class GamesController : ControllerBase
{
    private static readonly TimeSpan ScoreboardLife = TimeSpan.FromMinutes(30);
    private readonly NbaStatsClient _nba;
    private readonly AppDbContext _db;
    private readonly IMapper _mapper;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GamesController> _logger;

    public GamesController(NbaStatsClient nba, AppDbContext db, IMapper mapper, IMemoryCache cache, ILogger<GamesController> logger)
    {
        _nba = nba;
        _db = db;
        _mapper = mapper;
        _cache = cache;
        _logger = logger;
    }

    /// <summary>
    /// GET /api/games/upcoming
    /// Today's games by the Eastern calendar. An empty list means the NBA lists none. 503 means the list
    /// could not be loaded.
    /// </summary>
    [HttpGet("upcoming")]
    public async Task<ActionResult<List<UpcomingGameDto>>> GetUpcoming([FromServices] LiveGames live, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var today = NbaCalendar.DayOf(now);
        var cacheKey = ScoreboardKey(today);
        if (_cache.TryGetValue(cacheKey, out List<UpcomingGameDto>? cached))
            return Ok(live.AddTo(cached!, today, _cache.Get<DateTime>(ReadAt(cacheKey))));

        try
        {
            // The worker's saved copy avoids a call to the NBA.
            var saved = await _db.CachedScoreboards.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Date == today && c.FetchedAt >= now.AddMinutes(-20), ct);
            if (saved != null && await ReadSaved(saved, ct) is { } fromWorker)
                return Keep(fromWorker, StoredGames.Utc(saved.FetchedAt));

            // Before the older scoreboard, because each visit would ask for that one again while it fails.
            if (await LiveSlate(live, today, ct) is { } listed)
                return Ok(listed);

            var response = await _nba.GetAsync<ScoreboardV2Response>("scoreboardv2",
                new Dictionary<string, string>
                {
                    ["GameDate"] = today.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
                    ["LeagueID"] = "00",
                    ["DayOffset"] = "0",
                }, ct);
            if (response != null && await ParseScoreboard(response, ct) is { } games)
                return Keep(games, now);
            _logger.LogWarning("The NBA returned no readable scoreboard for {Date}", today);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load the scoreboard for {Date}", today);
        }
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Today's games are unavailable" });

        // Counted from the fetch, not the last visit. A busy page must not keep old scores alive.
        ActionResult<List<UpcomingGameDto>> Keep(List<UpcomingGameDto> games, DateTime fetchedUtc)
        {
            var until = new DateTimeOffset(fetchedUtc).Add(ScoreboardLife);
            _cache.Set(cacheKey, games, until);
            _cache.Set(ReadAt(cacheKey), fetchedUtc, until);
            return Ok(live.AddTo(games, today, fetchedUtc));
        }
    }

    public static string ScoreboardKey(DateOnly day) => $"scoreboard_{day:yyyyMMdd}";
    private static string ReadAt(string scoreboardKey) => scoreboardKey + "_read";

    private async Task<List<UpcomingGameDto>?> ReadSaved(CachedScoreboard saved, CancellationToken ct)
    {
        try
        {
            var response = JsonSerializer.Deserialize<ScoreboardV2Response>(saved.PayloadJson);
            return response == null ? null : await ParseScoreboard(response, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Failed to read the saved scoreboard, falling back to the NBA API");
            return null;
        }
    }

    /// <summary>
    /// GET /api/games/results?date=2026-12-20
    /// Stored finals for one NBA date. Reads the database only.
    /// </summary>
    [HttpGet("results")]
    public async Task<ActionResult<SlateResultsDto>> GetResults([FromQuery] string? date, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(date, StoredGames.DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return BadRequest(new { error = "date must be yyyy-MM-dd" });

        var cacheKey = $"game_results_{day:yyyyMMdd}";
        if (_cache.TryGetValue(cacheKey, out SlateResultsDto? cached))
            return Ok(cached);

        try
        {
            var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            var end = start.AddDays(1);
            var games = await StoredGames.Finals(_db)
                .Where(g => g.Date >= start && g.Date < end)
                .OrderBy(g => g.Id)
                .ToListAsync(ct);
            var scoreboard = await _db.CachedScoreboards.AsNoTracking().FirstOrDefaultAsync(c => c.Date == day, ct);
            var listed = StoredGames.ListedGames(scoreboard);

            var stored = games.Select(g => g.Id).ToHashSet();
            // A list that lacks a game we hold cannot prove that nothing else is missing.
            if (listed != null && !stored.IsSubsetOf(listed.Select(g => g.Id))) listed = null;
            // A stored final was played, whatever an older list says about it.
            var expected = listed?.Where(g => !g.Postponed || stored.Contains(g.Id)).Select(g => g.Id).ToHashSet();
            var updates = games.Select(g => g.IngestedAt).ToList();
            if (listed != null) updates.Add(scoreboard!.FetchedAt);

            var result = new SlateResultsDto
            {
                GameDate = StoredGames.Day(day),
                Coverage = expected == null ? "unknown" : expected.IsSubsetOf(stored) ? "complete" : "partial",
                Expected = expected?.Count,
                UpdatedAt = updates.Count == 0 ? null : StoredGames.Utc(updates.Max()),
                Games = await StoredGames.ToResultsAsync(_db, games, ct),
            };
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load results for {Date}", day);
            return StatusCode(500, new { error = "Failed to load results" });
        }
    }

    /// <summary>
    /// GET /api/games/0022600300
    /// A stored final with both box scores, or a game the live feed says has started. 404 for any other
    /// game, including one still to come.
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<GameDetailDto>> GetGame(string id, [FromServices] LiveGames live, CancellationToken ct)
    {
        var cacheKey = $"game_detail_{id}";
        if (_cache.TryGetValue(cacheKey, out GameDetailDto? cached))
            return Ok(cached);

        try
        {
            var game = await StoredGames.Finals(_db).Include(g => g.Season).FirstOrDefaultAsync(g => g.Id == id, ct);
            if (game == null)
                return await FromLive(id, live, ct) is { } started ? Ok(started) : NotFound();
            var factsKey = StoredGameFacts.Key(id);
            var facts = StoredGameFacts.Read(await _db.SyncStates.AsNoTracking().FirstOrDefaultAsync(s => s.Key == factsKey, ct), game.HomeScore, game.VisitorScore);

            var lines = await _db.PlayerGameStats.AsNoTracking()
                .Where(s => s.GameId == id)
                .Include(s => s.Player)
                .ToListAsync(ct);
            List<PlayerGameStatsDto> Players(int teamId) => lines
                .Where(s => s.TeamId == teamId)
                .OrderByDescending(s => s.Minutes).ThenBy(s => s.PlayerId)
                .Select(s => _mapper.Map<PlayerGameStatsDto>(s))
                .ToList();
            var home = Players(game.HomeTeamId);
            var visitor = Players(game.VisitorTeamId);

            var result = new GameDetailDto
            {
                Id = game.Id,
                GameDate = StoredGames.Day(game.Date),
                Arena = game.Arena,
                NeutralSite = facts.NeutralSite,
                HomePeriods = [.. facts.Home],
                VisitorPeriods = [.. facts.Visitor],
                HomeTeamId = game.HomeTeamId,
                VisitorTeamId = game.VisitorTeamId,
                HomeScore = game.HomeScore,
                VisitorScore = game.VisitorScore,
                Overtimes = StoredGames.Overtimes(home.Sum(p => p.Minutes), visitor.Sum(p => p.Minutes)),
                HomePlayers = home,
                VisitorPlayers = visitor,
                Pregame = await StoredGames.PregameAsync(_db, game, game.Season.Year, ct),
                UpdatedAt = StoredGames.Utc(game.IngestedAt),
            };
            _cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load game {GameId}", id);
            return StatusCode(500, new { error = "Failed to load game" });
        }
    }

    /// <summary>
    /// The live feed's own list, for when the worker has no recent copy of the older one. Null unless every listed game was
    /// read and both its teams are known, because a short list would look complete.
    /// </summary>
    private async Task<List<UpcomingGameDto>?> LiveSlate(LiveGames live, DateOnly today, CancellationToken ct)
    {
        if (await live.SlateAsync(today, ct) is not { } slate) return null;
        try
        {
            var teams = await _db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
            if (slate.Any(g => !teams.ContainsKey(g.HomeTeamId) || !teams.ContainsKey(g.VisitorTeamId))) return null;
            return slate.Select(g => new UpcomingGameDto
            {
                HomeTeam = _mapper.Map<TeamDto>(teams[g.HomeTeamId]),
                VisitorTeam = _mapper.Map<TeamDto>(teams[g.VisitorTeamId]),
                Game = new GameDto
                {
                    Id = g.Id,
                    // Midnight Eastern means no tip time, as in the older feed.
                    Date = (g.Tipoff ?? TimeZoneInfo.ConvertTimeToUtc(today.ToDateTime(TimeOnly.MinValue), NbaCalendar.Eastern)).ToString("O"),
                    Status = g.Status,
                    HomeTeamId = g.HomeTeamId,
                    VisitorTeamId = g.VisitorTeamId,
                    HomeScore = g.HomeScore ?? 0,
                    VisitorScore = g.VisitorScore ?? 0,
                    Arena = g.Arena,
                    Tipoff = g.Tipoff,
                    NeutralSite = g.NeutralSite,
                },
            }).ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to load teams for the live games");
            return null;
        }
    }

    /// <summary>Never cached here. LiveGames decides how old an answer may get.</summary>
    private async Task<GameDetailDto?> FromLive(string id, LiveGames live, CancellationToken ct)
    {
        if (await live.FindAsync(id, ct) is not { Value: { HomeScore: { } homeScore, VisitorScore: { } visitorScore } game, At: var at })
            return null;
        var day = NbaCalendar.DayOf(game.Tipoff ?? at.AddHours(-4));
        var listed = _cache.Get<List<UpcomingGameDto>>(ScoreboardKey(day))?.FirstOrDefault(g => g.Game.Id == id);
        return new GameDetailDto
        {
            Id = id,
            GameDate = StoredGames.Day(day),
            Status = game.Status,
            Tipoff = game.Tipoff,
            Arena = game.Arena.Length > 0 ? game.Arena : listed?.Game.Arena ?? "",
            NeutralSite = game.NeutralSite,
            HomeTeamId = game.HomeTeamId,
            VisitorTeamId = game.VisitorTeamId,
            HomeScore = homeScore,
            VisitorScore = visitorScore,
            Period = game.Period,
            Clock = game.Clock,
            Overtimes = game.Status == ProviderFeed.Final && game.HomePeriods.Count >= 4 ? game.HomePeriods.Count - 4 : null,
            HomePeriods = [.. game.HomePeriods],
            VisitorPeriods = [.. game.VisitorPeriods],
            UpdatedAt = at,
        };
    }

    /// <summary>Null when the response has no game list, which is not the same as a day without games.</summary>
    private async Task<List<UpcomingGameDto>?> ParseScoreboard(ScoreboardV2Response resp, CancellationToken ct)
    {
        var gameHeader = resp.ResultSets.FirstOrDefault(rs => rs.Name == "GameHeader");
        var lineScore = resp.ResultSets.FirstOrDefault(rs => rs.Name == "LineScore");

        if (gameHeader == null)
            return null;

        var gh = gameHeader.Headers;
        int gameIdIdx = gh.IndexOf("GAME_ID");
        int statusIdx = gh.IndexOf("GAME_STATUS_TEXT");
        int homeTeamIdx = gh.IndexOf("HOME_TEAM_ID");
        int visitorTeamIdx = gh.IndexOf("VISITOR_TEAM_ID");
        int arenaIdx = gh.IndexOf("ARENA_NAME");
        int dateIdx = gh.IndexOf("GAME_DATE_EST");

        // Build lookups from LineScore: scores and team info (fallback when team not in DB)
        var scores = new Dictionary<(string gameId, int teamId), int>();
        var lineScoreTeams = new Dictionary<int, TeamDto>();
        if (lineScore != null)
        {
            var lh = lineScore.Headers;
            int lsGameIdIdx = lh.IndexOf("GAME_ID");
            int lsTeamIdIdx = lh.IndexOf("TEAM_ID");
            int lsPtsIdx = lh.IndexOf("PTS");
            int lsAbbrIdx = lh.IndexOf("TEAM_ABBREVIATION");
            int lsCityIdx = lh.IndexOf("TEAM_CITY_NAME");
            int lsNameIdx = lh.IndexOf("TEAM_NICKNAME");

            foreach (var row in lineScore.RowSet)
            {
                var gid = row[lsGameIdIdx].GetString() ?? "";
                var tid = row[lsTeamIdIdx].GetInt32();
                var pts = lsPtsIdx >= 0 && row[lsPtsIdx].ValueKind != JsonValueKind.Null
                    ? row[lsPtsIdx].GetInt32() : 0;
                scores[(gid, tid)] = pts;

                if (!lineScoreTeams.ContainsKey(tid))
                {
                    var abbr = lsAbbrIdx >= 0 ? (row[lsAbbrIdx].GetString() ?? "") : "";
                    var city = lsCityIdx >= 0 ? (row[lsCityIdx].GetString() ?? "") : "";
                    var name = lsNameIdx >= 0 ? (row[lsNameIdx].GetString() ?? "") : "";
                    lineScoreTeams[tid] = new TeamDto
                    {
                        Id = tid,
                        Abbreviation = abbr,
                        City = city,
                        Name = name,
                        FullName = $"{city} {name}".Trim(),
                    };
                }
            }
        }

        // Pre-load all team IDs we need
        var allTeamIds = gameHeader.RowSet
            .SelectMany(row => new[] { row[homeTeamIdx].GetInt32(), row[visitorTeamIdx].GetInt32() })
            .Distinct()
            .ToList();

        var teams = await _db.Teams
            .Where(t => allTeamIds.Contains(t.Id))
            .ToDictionaryAsync(t => t.Id, ct);

        var result = new List<UpcomingGameDto>();
        var seen = new HashSet<string>();
        foreach (var row in gameHeader.RowSet)
        {
            var gameId = row[gameIdIdx].GetString() ?? "";
            if (!seen.Add(gameId)) continue;
            var homeTeamId = row[homeTeamIdx].GetInt32();
            var visitorTeamId = row[visitorTeamIdx].GetInt32();
            var statusText = row[statusIdx].GetString() ?? "";
            var arena = arenaIdx >= 0 ? (row[arenaIdx].GetString() ?? "") : "";
            var dateRaw = dateIdx >= 0 ? (row[dateIdx].GetString() ?? "") : "";

            // Use DB team data, falling back to LineScore data when team not in DB
            TeamDto homeTeamDto;
            TeamDto visitorTeamDto;

            if (teams.TryGetValue(homeTeamId, out var homeTeam))
            {
                homeTeamDto = new TeamDto
                {
                    Id = homeTeam.Id, Name = homeTeam.Name, FullName = homeTeam.FullName,
                    Abbreviation = homeTeam.Abbreviation, City = homeTeam.City,
                    Conference = homeTeam.Conference, Division = homeTeam.Division,
                };
            }
            else if (lineScoreTeams.TryGetValue(homeTeamId, out var lsHome))
            {
                homeTeamDto = lsHome;
            }
            else continue;

            if (teams.TryGetValue(visitorTeamId, out var visitorTeam))
            {
                visitorTeamDto = new TeamDto
                {
                    Id = visitorTeam.Id, Name = visitorTeam.Name, FullName = visitorTeam.FullName,
                    Abbreviation = visitorTeam.Abbreviation, City = visitorTeam.City,
                    Conference = visitorTeam.Conference, Division = visitorTeam.Division,
                };
            }
            else if (lineScoreTeams.TryGetValue(visitorTeamId, out var lsVisitor))
            {
                visitorTeamDto = lsVisitor;
            }
            else continue;

            scores.TryGetValue((gameId, homeTeamId), out var homeScore);
            scores.TryGetValue((gameId, visitorTeamId), out var visitorScore);

            var status = MapStatus(statusText);
            var date = ParseGameDateTime(dateRaw, statusText);

            result.Add(new UpcomingGameDto
            {
                Game = new GameDto
                {
                    Id = gameId,
                    Date = date,
                    Status = status,
                    HomeTeamId = homeTeamId,
                    VisitorTeamId = visitorTeamId,
                    HomeScore = homeScore,
                    VisitorScore = visitorScore,
                    Arena = arena,
                },
                HomeTeam = homeTeamDto,
                VisitorTeam = visitorTeamDto,
            });
        }

        // Games were listed but none could be matched to its teams. That is not an empty day.
        if (result.Count == 0 && gameHeader.RowSet.Count > 0)
            return null;
        return result;
    }

    private static string MapStatus(string statusText)
    {
        if (statusText.Contains("Final", StringComparison.OrdinalIgnoreCase))
            return "Final";
        if (statusText.Contains("ET", StringComparison.OrdinalIgnoreCase)
            || statusText.Contains("PM", StringComparison.OrdinalIgnoreCase)
            || statusText.Contains("AM", StringComparison.OrdinalIgnoreCase))
            return "Scheduled";
        return "In Progress";
    }
    private static readonly Regex GameTimeRegex =
        new(@"(\d{1,2}:\d{2}\s*[AP]M)\s*ET", RegexOptions.IgnoreCase);

    private static string ParseGameDateTime(string dateRaw, string statusText)
    {
        if (!DateTime.TryParse(dateRaw, out var dateOnly))
        {
            return DateTime.UtcNow.ToString("O");
        }

        // Try to extract time like "7:30 PM ET"
        var match = GameTimeRegex.Match(statusText ?? "");

        DateTime easternDateTime;

        if (match.Success)
        {
            // Parse the time portion
            if (!DateTime.TryParse(
                    match.Groups[1].Value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out var parsedTime))
            {
                parsedTime = DateTime.MinValue;
            }

            easternDateTime = new DateTime(
                dateOnly.Year,
                dateOnly.Month,
                dateOnly.Day,
                parsedTime.Hour,
                parsedTime.Minute,
                0,
                DateTimeKind.Unspecified
            );
        }
        else
        {
            // Fallback for "Final", "Halftime", etc.
            easternDateTime = new DateTime(
                dateOnly.Year,
                dateOnly.Month,
                dateOnly.Day,
                0,
                0,
                0,
                DateTimeKind.Unspecified
            );
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(
            easternDateTime,
            NbaCalendar.Eastern
        );

        return utc.ToString("O");
    }
}
