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
public partial class GamesController(NbaStatsClient nba, AppDbContext db, IMemoryCache cache, ILogger<GamesController> logger) : ControllerBase
{
    private static readonly TimeSpan ScoreboardLife = TimeSpan.FromMinutes(30);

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
        if (cache.TryGetValue(cacheKey, out List<UpcomingGameDto>? cached))
            return Ok(live.AddTo(cached!, today, cache.TryGetValue(ReadAt(cacheKey), out DateTime readAt) ? readAt : now));

        try
        {
            // The worker's saved copy avoids a call to the NBA.
            var saved = await db.CachedScoreboards.AsNoTracking()
                .FirstOrDefaultAsync(c => c.Date == today && c.FetchedAt >= now.AddMinutes(-20), ct);
            if (saved != null && await ReadSaved(saved, ct) is { } fromWorker)
                return Keep(fromWorker, StoredGames.Utc(saved.FetchedAt));

            // Before the older scoreboard, because each visit would ask for that one again while it fails.
            if (await LiveSlate(live, today, ct) is { } listed)
                return Ok(listed);

            // The live feed shares this queue. Give up before the web server's 60 seconds run out.
            using var patience = CancellationTokenSource.CreateLinkedTokenSource(ct);
            if (live.On) patience.CancelAfter(TimeSpan.FromSeconds(30));
            var response = await nba.GetAsync<ScoreboardV2Response>("scoreboardv2",
                new Dictionary<string, string>
                {
                    ["GameDate"] = today.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture),
                    ["LeagueID"] = "00",
                    ["DayOffset"] = "0",
                }, patience.Token);
            if (response != null && await ParseScoreboard(response, ct) is { } games)
                return Keep(games, now);
            logger.LogWarning("The NBA returned no readable scoreboard for {Date}", today);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load the scoreboard for {Date}", today);
        }
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Today's games are unavailable" });

        // Counted from the fetch, not the last visit. A busy page must not keep old scores alive.
        ActionResult<List<UpcomingGameDto>> Keep(List<UpcomingGameDto> games, DateTime fetchedUtc)
        {
            var until = new DateTimeOffset(fetchedUtc).Add(ScoreboardLife);
            // The time first, so nobody finds a list without one.
            cache.Set(ReadAt(cacheKey), fetchedUtc, until);
            cache.Set(cacheKey, games, until);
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
            logger.LogWarning(ex, "Failed to read the saved scoreboard, falling back to the NBA API");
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
        if (cache.TryGetValue(cacheKey, out SlateResultsDto? cached))
            return Ok(cached);

        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = start.AddDays(1);
        var finals = StoredGames.Finals(db).Where(g => g.Date >= start && g.Date < end);
        var games = await finals.OrderBy(g => g.Id).Scores().ToListAsync(ct);
        var scoreboard = await db.CachedScoreboards.AsNoTracking().FirstOrDefaultAsync(c => c.Date == day, ct);
        var listed = StoredGames.ListedGames(scoreboard);

        var stored = games.Select(g => g.Id).ToHashSet();
        // A list that lacks a game we hold cannot prove that nothing else is missing.
        if (listed != null && !stored.IsSubsetOf(listed.Select(g => g.Id))) listed = null;
        // A stored final was played, whatever an older list says about it.
        var expected = listed?.Where(g => !g.Postponed || stored.Contains(g.Id)).Select(g => g.Id).ToHashSet();
        var updates = await finals.Select(g => g.IngestedAt).ToListAsync(ct);
        if (listed != null) updates.Add(scoreboard!.FetchedAt);

        var result = new SlateResultsDto
        {
            GameDate = StoredGames.Day(day),
            Coverage = expected == null ? "unknown" : expected.IsSubsetOf(stored) ? "complete" : "partial",
            Expected = expected?.Count,
            UpdatedAt = updates.Count == 0 ? null : StoredGames.Utc(updates.Max()),
            Games = await StoredGames.ToResultsAsync(db, games, ct),
        };
        cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result);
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
        if (cache.TryGetValue(cacheKey, out GameDetailDto? cached))
            return Ok(cached);

        var game = await StoredGames.Finals(db).Include(g => g.Season).FirstOrDefaultAsync(g => g.Id == id, ct);
        if (game == null)
            return await FromLive(id, live, ct) is { } started ? Ok(started) : NotFound();
        var factsKey = StoredGameFacts.Key(id);
        var facts = StoredGameFacts.Read(await db.SyncStates.AsNoTracking().FirstOrDefaultAsync(s => s.Key == factsKey, ct), game.HomeScore, game.VisitorScore);

        var lines = await db.PlayerGameStats.AsNoTracking()
            .Where(s => s.GameId == id)
            .Include(s => s.Player)
            .ToListAsync(ct);
        List<PlayerGameStatsDto> Players(int teamId) => lines
            .Where(s => s.TeamId == teamId)
            .OrderByDescending(s => s.Minutes).ThenBy(s => s.PlayerId)
            .Select(s => s.ToDto())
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
            Pregame = await StoredGames.PregameAsync(db, game, game.Season.Year, ct),
            UpdatedAt = StoredGames.Utc(game.IngestedAt),
        };
        cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result);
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
            var teams = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
            if (slate.Any(g => !teams.ContainsKey(g.HomeTeamId) || !teams.ContainsKey(g.VisitorTeamId))) return null;
            return slate.Select(g => new UpcomingGameDto
            {
                HomeTeam = teams[g.HomeTeamId].ToDto(),
                VisitorTeam = teams[g.VisitorTeamId].ToDto(),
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
            logger.LogError(ex, "Failed to load teams for the live games");
            return null;
        }
    }

    /// <summary>Never cached here. LiveGames decides how old an answer may get.</summary>
    private async Task<GameDetailDto?> FromLive(string id, LiveGames live, CancellationToken ct)
    {
        if (await live.FindAsync(id, ct) is not { Value: { HomeScore: { } homeScore, VisitorScore: { } visitorScore } game, At: var at })
            return null;
        var day = NbaCalendar.DayOf(game.Tipoff ?? at.AddHours(-4));
        var listed = cache.Get<List<UpcomingGameDto>>(ScoreboardKey(day))?.FirstOrDefault(g => g.Game.Id == id);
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
    private async Task<List<UpcomingGameDto>?> ParseScoreboard(ScoreboardV2Response response, CancellationToken ct)
    {
        if (response.Rows("GameHeader") is not { } listed)
            return null;

        var lines = response.Rows("LineScore") ?? [];
        // Our own team first, then the scoreboard's name for a team we do not store.
        var teams = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, t => t.ToDto(), ct);
        foreach (var line in lines)
        {
            var (city, name) = (line.Text("TEAM_CITY_NAME"), line.Text("TEAM_NICKNAME"));
            teams.TryAdd(line.Id("TEAM_ID"), new TeamDto
            {
                Id = line.Id("TEAM_ID"), Abbreviation = line.Text("TEAM_ABBREVIATION"),
                City = city, Name = name, FullName = $"{city} {name}".Trim(),
            });
        }

        var result = new List<UpcomingGameDto>();
        foreach (var row in listed.DistinctBy(row => row.Required("GAME_ID")))
        {
            var id = row.Required("GAME_ID");
            var status = row.Required("GAME_STATUS_TEXT");
            if (!teams.TryGetValue(row.Id("HOME_TEAM_ID"), out var home) || !teams.TryGetValue(row.Id("VISITOR_TEAM_ID"), out var visitor))
                continue;
            int Score(int teamId) => lines.LastOrDefault(l => l.Required("GAME_ID") == id && l.Id("TEAM_ID") == teamId)?.Number("PTS") ?? 0;
            result.Add(new UpcomingGameDto
            {
                Game = new GameDto
                {
                    Id = id,
                    Date = TipOff(row.Text("GAME_DATE_EST"), status),
                    Status = MapStatus(status),
                    HomeTeamId = home.Id,
                    VisitorTeamId = visitor.Id,
                    HomeScore = Score(home.Id),
                    VisitorScore = Score(visitor.Id),
                    Arena = row.Text("ARENA_NAME"),
                },
                HomeTeam = home,
                VisitorTeam = visitor,
            });
        }

        // Games were listed but none could be matched to its teams. That is not an empty day.
        return result.Count == 0 && listed.Count > 0 ? null : result;
    }

    private static string MapStatus(string status)
    {
        bool Has(string word) => status.Contains(word, StringComparison.OrdinalIgnoreCase);
        return Has("Final") ? "Final" : Has("ET") || Has("PM") || Has("AM") ? "Scheduled" : "In Progress";
    }

    [GeneratedRegex(@"(\d{1,2}:\d{2}\s*[AP]M)\s*ET", RegexOptions.IgnoreCase)]
    private static partial Regex TipTime();

    /// <summary>The start in UTC. Without a tip time in the status it is midnight Eastern of the game's date.</summary>
    private static string TipOff(string date, string status)
    {
        if (!DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            return DateTime.UtcNow.ToString("O");
        TimeOnly.TryParse(TipTime().Match(status).Groups[1].Value, CultureInfo.InvariantCulture, out var time);
        var eastern = DateOnly.FromDateTime(day).ToDateTime(time, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(eastern, NbaCalendar.Eastern).ToString("O");
    }
}
