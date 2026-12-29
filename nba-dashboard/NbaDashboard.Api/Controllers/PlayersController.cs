using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Queries;
using NbaDashboard.Core;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;

namespace NbaDashboard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PlayersController(AppDbContext db, IMemoryCache cache) : ControllerBase
{
    [HttpGet("season-averages")]
    public async Task<ActionResult<Dictionary<int, PlayerSeasonAvgDto>>> GetSeasonAverages(
        [FromQuery] string? teamIds, CancellationToken ct)
    {
        if (PublicInput.TeamIds(teamIds, out var error) is not { } ids)
            return BadRequest(new { error });

        int seasonYear = StoredGames.CurrentSeasonYear();
        // One entry for the whole league. An entry per combination of teams would have no useful limit.
        var cacheKey = $"season_avg_{seasonYear}";

        if (cache.TryGetValue(cacheKey, out List<(int TeamId, PlayerSeasonAvgDto Average)>? cached))
            return Ok(ForTeams(cached!));

        var season = await db.Seasons.FirstOrDefaultAsync(s => s.Year == seasonYear, ct);
        if (season == null)
            return Ok(new Dictionary<int, PlayerSeasonAvgDto>());

        var stats = await db.PlayerSeasonStats
            .Where(s => s.SeasonId == season.Id)
            .Include(s => s.Player)
            .ToListAsync(ct);

        var league = StoredGames.LatestPerPlayer(stats).Select(s => (s.TeamId, Average: s.ToDto())).ToList();

        cache.Set(cacheKey, league, TimeSpan.FromHours(1));

        return Ok(ForTeams(league));

        Dictionary<int, PlayerSeasonAvgDto> ForTeams(List<(int TeamId, PlayerSeasonAvgDto Average)> rows) =>
            rows.Where(r => ids.Contains(r.TeamId)).ToDictionary(r => r.Average.PlayerId, r => r.Average);
    }

    [HttpGet("search")]
    public async Task<ActionResult<List<PlayerSearchResultDto>>> SearchPlayers(
        [FromQuery] string? query,
        CancellationToken ct)
    {
        var normalized = query?.Trim().ToLowerInvariant();
        // No player's name is longer than the limit, so nothing can match.
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > PublicInput.MaxSearchLength)
            return Ok(new List<PlayerSearchResultDto>());

        var cacheKey = $"player_search_{normalized}";
        if (cache.TryGetValue(cacheKey, out List<PlayerSearchResultDto>? cached))
            return Ok(cached);

        var todayUtc = DateTime.UtcNow.Date;

        var results = await ValidPlayerGames(todayUtc)
            .Where(s => (s.Player.FirstName + " " + s.Player.LastName).ToLower().Contains(normalized))
            .GroupBy(s => new
            {
                s.PlayerId,
                s.Player.FirstName,
                s.Player.LastName,
                s.Player.Position,
                s.Player.JerseyNumber,
                s.Player.IsActive,
                CurrentTeamId = s.Player.TeamId,
                CurrentTeamName = s.Player.Team.FullName,
                CurrentTeamAbbreviation = s.Player.Team.Abbreviation,
            })
            .Select(g => new PlayerSearchResultDto
            {
                PlayerId = g.Key.PlayerId,
                PlayerName = g.Key.FirstName + " " + g.Key.LastName,
                Position = g.Key.Position,
                JerseyNumber = g.Key.JerseyNumber,
                CurrentTeamId = g.Key.CurrentTeamId,
                CurrentTeamName = g.Key.CurrentTeamName,
                CurrentTeamAbbreviation = g.Key.CurrentTeamAbbreviation,
                IsActive = g.Key.IsActive,
                FirstSeasonYear = g.Min(s => s.Game.Season.Year),
                LastSeasonYear = g.Max(s => s.Game.Season.Year),
                GamesPlayed = g.Count(),
            })
            .OrderByDescending(p => p.IsActive)
            .ThenByDescending(p => p.LastSeasonYear)
            .ThenBy(p => p.PlayerName)
            .Take(20)
            .AsNoTracking()
            .ToListAsync(ct);

        // Misses are not kept. Only parts of real names can fill the cache.
        if (results.Count > 0)
            cache.Set(cacheKey, results, TimeSpan.FromMinutes(15));

        return Ok(results);
    }

    [HttpGet("history")]
    public async Task<ActionResult<PlayerHistoryResponseDto>> GetHistory(
        [FromQuery] int playerId,
        [FromQuery] int fromSeason = 1996,
        [FromQuery(Name = "toSeason")] int? lastSeason = null,
        CancellationToken ct = default)
    {
        var toSeason = lastSeason ?? StoredGames.CurrentSeasonYear();
        if (playerId <= 0)
            return BadRequest(new { error = "playerId is required" });

        if (PublicInput.SeasonRangeError(fromSeason, toSeason) is { } error)
            return BadRequest(new { error });

        var cacheKey = $"player_history_{playerId}_{fromSeason}_{toSeason}";
        if (cache.TryGetValue(cacheKey, out PlayerHistoryResponseDto? cached))
            return Ok(cached);

        var todayUtc = DateTime.UtcNow.Date;

        var player = await db.Players
            .Include(p => p.Team)
            .FirstOrDefaultAsync(p => p.Id == playerId, ct);

        if (player == null)
            return NotFound();

        var availableSeasonYears = await ValidPlayerGames(todayUtc)
            .Where(s => s.PlayerId == playerId)
            .Select(s => s.Game.Season.Year)
            .Distinct()
            .OrderBy(y => y)
            .ToListAsync(ct);

        if (availableSeasonYears.Count == 0)
            return NotFound();

        var rows = await (
            from stats in ValidPlayerGames(todayUtc).Include(s => s.Game).ThenInclude(g => g.Season)
            where stats.PlayerId == playerId && stats.Game.Season.Year >= fromSeason && stats.Game.Season.Year <= toSeason
            join row in db.PlayerGameAdvanced
                on new { stats.GameId, stats.PlayerId } equals new { row.GameId, row.PlayerId } into found
            from advanced in found.DefaultIfEmpty()
            orderby stats.Game.Date descending, stats.GameId descending
            select new Line(stats, advanced)).AsNoTracking().ToListAsync(ct);

        PlayerHistoryGameDto? Top(IEnumerable<Line> ranked) => ranked.Select(ToGameDto).FirstOrDefault();
        var result = new PlayerHistoryResponseDto
        {
            Player = new PlayerHistoryPlayerDto
            {
                PlayerId = player.Id,
                PlayerName = $"{player.FirstName} {player.LastName}",
                Position = player.Position,
                JerseyNumber = player.JerseyNumber,
                IsActive = player.IsActive,
                CurrentTeamId = player.TeamId,
                CurrentTeamName = player.Team.FullName,
                CurrentTeamAbbreviation = player.Team.Abbreviation,
                FirstSeasonYear = availableSeasonYears[0],
                LastSeasonYear = availableSeasonYears[^1],
            },
            AvailableSeasonYears = availableSeasonYears,
            Metrics = new PlayerHistoryMetricsDto
            {
                TotalGames = rows.Count,
                SeasonsCovered = rows.Select(r => r.Season).Distinct().Count(),
                AvgMinutes = Average(rows, r => r.Stats.Minutes),
                AvgPoints = Average(rows, r => r.Stats.Points),
                AvgRebounds = Average(rows, r => r.Stats.Rebounds),
                AvgAssists = Average(rows, r => r.Stats.Assists),
            },
            GameLog = rows.Select(ToGameDto).ToList(),
            SeasonStats = rows.GroupBy(r => r.Season).OrderBy(g => g.Key).Select(g => Summarize(new PlayerHistorySeasonDatumDto
            {
                SeasonYear = g.Key,
                SeasonLabel = NbaCalendar.SeasonLabel(g.Key),
            }, g)).ToList(),
            HomeAwaySplits = [Split("home", "Home", r => r.IsHome), Split("away", "Away", r => !r.IsHome)],
            WinLossSplits = [Split("wins", "Wins", r => r.Won), Split("losses", "Losses", r => !r.Won)],
            // The rows are newest first, so the latest game wins a tie.
            Highlights = new PlayerHistoryHighlightsDto
            {
                HighestPoints = Top(rows.OrderByDescending(r => r.Stats.Points)),
                HighestRebounds = Top(rows.OrderByDescending(r => r.Stats.Rebounds)),
                HighestAssists = Top(rows.OrderByDescending(r => r.Stats.Assists)),
                BestEfficiency = Top(rows.Where(r => r.Advanced != null).OrderByDescending(r => r.Advanced!.TsPct)
                    .ThenByDescending(r => r.Stats.FieldGoalsAttempted + r.Stats.FreeThrowsAttempted)),
                WorstShooting = Top(rows.Where(r => r.Stats.FieldGoalsAttempted > 0).OrderBy(r => r.Stats.FieldGoalPct)
                    .ThenByDescending(r => r.Stats.FieldGoalsAttempted)),
                BestPlusMinus = Top(rows.OrderByDescending(r => r.Stats.PlusMinus)),
                WorstPlusMinus = Top(rows.OrderBy(r => r.Stats.PlusMinus)),
            },
        };
        PlayerHistorySplitDto Split(string key, string label, Func<Line, bool> part) =>
            Summarize(new PlayerHistorySplitDto { Key = key, Label = label }, rows.Where(part));

        cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result);
    }

    private IQueryable<PlayerGameStats> ValidPlayerGames(DateTime todayUtc) =>
        StoredGames.Appearances(db).Where(s => !s.Game.Postseason && s.Game.Date.Date <= todayUtc);

    /// <summary>One game played. Advanced is null when that box score never arrived.</summary>
    private sealed record Line(PlayerGameStats Stats, PlayerGameAdvanced? Advanced)
    {
        public Game Game => Stats.Game;
        public int Season => Game.Season.Year;
        public bool IsHome => Stats.TeamId == Game.HomeTeamId;
        public bool Won => IsHome == Game.HomeScore > Game.VisitorScore;
    }

    private static PlayerHistoryGameDto ToGameDto(Line line)
    {
        var (stats, advanced, game) = (line.Stats, line.Advanced, line.Game);
        return new PlayerHistoryGameDto
        {
            GameId = game.Id,
            Date = StoredGames.Day(game.Date),
            SeasonYear = line.Season,
            TeamId = stats.TeamId,
            OpponentTeamId = line.IsHome ? game.VisitorTeamId : game.HomeTeamId,
            IsHome = line.IsHome,
            Won = line.Won,
            HomeTeamId = game.HomeTeamId,
            AwayTeamId = game.VisitorTeamId,
            HomeScore = game.HomeScore,
            AwayScore = game.VisitorScore,
            StartPosition = stats.StartPosition,
            Minutes = Round(stats.Minutes, 1),
            Points = stats.Points,
            Rebounds = stats.Rebounds,
            Assists = stats.Assists,
            Steals = stats.Steals,
            Blocks = stats.Blocks,
            Turnovers = stats.Turnovers,
            PersonalFouls = stats.PersonalFouls,
            PlusMinus = stats.PlusMinus,
            FieldGoalsMade = stats.FieldGoalsMade,
            FieldGoalsAttempted = stats.FieldGoalsAttempted,
            FieldGoalPct = Round(stats.FieldGoalPct, 3),
            ThreePointersMade = stats.ThreePointersMade,
            ThreePointersAttempted = stats.ThreePointersAttempted,
            ThreePointPct = Round(stats.ThreePointPct, 3),
            FreeThrowsMade = stats.FreeThrowsMade,
            FreeThrowsAttempted = stats.FreeThrowsAttempted,
            FreeThrowPct = Round(stats.FreeThrowPct, 3),
            OffensiveRebounds = stats.OffensiveRebounds,
            DefensiveRebounds = stats.DefensiveRebounds,
            OffRating = Round(advanced?.OffRating, 1),
            DefRating = Round(advanced?.DefRating, 1),
            NetRating = Round(advanced?.NetRating, 1),
            AstPct = Round(advanced?.AstPct, 3),
            OrebPct = Round(advanced?.OrebPct, 3),
            DrebPct = Round(advanced?.DrebPct, 3),
            RebPct = Round(advanced?.RebPct, 3),
            EfgPct = Round(advanced?.EfgPct, 3),
            TsPct = Round(advanced?.TsPct, 3),
            UsgPct = Round(advanced?.UsgPct, 3),
            Pace = Round(advanced?.Pace, 1),
            Pie = Round(advanced?.Pie, 3),
        };
    }

    private static T Summarize<T>(T dto, IEnumerable<Line> lines) where T : PlayerHistoryAveragesDto
    {
        var games = lines.ToList();
        var advanced = games.Where(g => g.Advanced != null).Select(g => g.Advanced!).ToList();
        int Sum(Func<PlayerGameStats, int> stat) => games.Sum(g => stat(g.Stats));
        double PerGame(Func<PlayerGameStats, int> stat) => Average(games, g => stat(g.Stats));
        double? Advanced(Func<PlayerGameAdvanced, decimal> stat, int digits) => advanced.Count == 0 ? null : Round(advanced.Average(stat), digits);
        static double Rate(int made, int attempted) => attempted == 0 ? 0 : Math.Round((double)made / attempted, 3);
        var (shots, threes, freeThrows) = (Sum(s => s.FieldGoalsAttempted), Sum(s => s.ThreePointersMade), Sum(s => s.FreeThrowsAttempted));

        dto.GamesPlayed = games.Count;
        dto.Minutes = Average(games, g => g.Stats.Minutes);
        dto.Points = PerGame(s => s.Points);
        dto.Rebounds = PerGame(s => s.Rebounds);
        dto.Assists = PerGame(s => s.Assists);
        dto.Steals = PerGame(s => s.Steals);
        dto.Blocks = PerGame(s => s.Blocks);
        dto.Turnovers = PerGame(s => s.Turnovers);
        dto.PlusMinus = PerGame(s => s.PlusMinus);
        dto.FieldGoalPct = Rate(Sum(s => s.FieldGoalsMade), shots);
        dto.ThreePointPct = Rate(threes, Sum(s => s.ThreePointersAttempted));
        dto.FreeThrowPct = Rate(Sum(s => s.FreeThrowsMade), freeThrows);
        dto.EfgPct = Round(StoredGames.EffectiveFieldGoalPct(Sum(s => s.FieldGoalsMade), threes, shots), 3);
        dto.TsPct = Round(StoredGames.TrueShooting(Sum(s => s.Points), shots, freeThrows), 3);
        dto.NetRating = Advanced(a => a.NetRating, 1);
        dto.UsgPct = Advanced(a => a.UsgPct, 3);
        dto.AstPct = Advanced(a => a.AstPct, 3);
        dto.RebPct = Advanced(a => a.RebPct, 3);
        dto.Pie = Advanced(a => a.Pie, 3);
        return dto;
    }

    private static double Average(List<Line> games, Func<Line, decimal> stat) => games.Count == 0 ? 0 : Round(games.Average(stat), 1);
    private static double Round(decimal value, int digits) => Math.Round((double)value, digits);
    private static double? Round(decimal? value, int digits) => value is { } known ? Round(known, digits) : null;
}
