using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Queries;
using NbaDashboard.Core.Entities;
using NbaDashboard.Infrastructure.Data;

namespace NbaDashboard.Api.Controllers;

/// <summary>
/// Who is playing better or worse than before. A window of 5 or 10 compares the latest games with the
/// earlier ones this season, and needs at least as many earlier games. "season" compares with last season.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class HotController(AppDbContext db, IMemoryCache cache) : ControllerBase
{
    private static readonly TimeSpan Life = TimeSpan.FromMinutes(5);

    [HttpGet("players")]
    public Task<ActionResult<HotPlayersResponseDto>> GetHotPlayers([FromQuery] string window = "5", CancellationToken ct = default) =>
        Compare("players", window, PlayersOverGames, PlayersOverSeasons, ct);

    [HttpGet("teams")]
    public Task<ActionResult<HotTeamsResponseDto>> GetHotTeams([FromQuery] string window = "5", CancellationToken ct = default) =>
        Compare("teams", window, TeamsOverGames, TeamsOverSeasons, ct);

    private async Task<ActionResult<T>> Compare<T>(string kind, string window,
        Func<int, int, CancellationToken, Task<T>> overGames, Func<int, int, CancellationToken, Task<T>> overSeasons,
        CancellationToken ct) where T : new()
    {
        var year = StoredGames.CurrentSeasonYear();
        var cacheKey = $"hot_{kind}_{year}_{window}";
        if (cache.TryGetValue(cacheKey, out T? cached))
            return Ok(cached);

        var seasons = await db.Seasons.Where(s => s.Year == year || s.Year == year - 1).ToDictionaryAsync(s => s.Year, s => s.Id, ct);
        if (!seasons.TryGetValue(year, out var current))
            return Ok(new T());

        T result;
        switch (window)
        {
            case "5": result = await overGames(current, 5, ct); break;
            case "10": result = await overGames(current, 10, ct); break;
            case "season": result = seasons.TryGetValue(year - 1, out var last) ? await overSeasons(current, last, ct) : new T(); break;
            default: return BadRequest("window must be 5, 10, or season");
        }
        cache.Set(cacheKey, result, Life);
        return Ok(result);
    }

    // ─── Players ───

    /// <summary>TsPct and NetRating are null when no advanced box score arrived.</summary>
    private sealed record PlayerForm(int Games, decimal Points, decimal Rebounds, decimal Assists, decimal FgPct, decimal? TsPct, decimal? NetRating);

    private async Task<HotPlayersResponseDto> PlayersOverGames(int seasonId, int window, CancellationToken ct)
    {
        var lines = await StoredGames.Appearances(db)
            .Where(s => s.Game.SeasonId == seasonId && s.Minutes >= 2m)
            .OrderByDescending(s => s.Game.Date)
            .Select(s => new { s.PlayerId, s.GameId, s.Points, s.Rebounds, s.Assists, s.FieldGoalPct })
            .ToListAsync(ct);
        var advanced = await db.PlayerGameAdvanced
            .Where(s => s.Game.SeasonId == seasonId)
            .Select(s => new { s.PlayerId, s.GameId, s.TsPct, s.NetRating })
            .ToDictionaryAsync(s => (s.PlayerId, s.GameId), ct);
        var players = await db.Players.AsNoTracking().Include(p => p.Team).ToDictionaryAsync(p => p.Id, ct);

        return Rank(lines.GroupBy(s => s.PlayerId).Where(g => g.Count() >= window * 2).Select(g =>
        {
            var forms = new[] { g.Take(window).ToList(), g.Skip(window).ToList() }.Select(games =>
            {
                var known = games.Where(s => advanced.ContainsKey((s.PlayerId, s.GameId))).Select(s => advanced[(s.PlayerId, s.GameId)]).ToList();
                return new PlayerForm(games.Count, games.Average(s => (decimal)s.Points), games.Average(s => (decimal)s.Rebounds),
                    games.Average(s => (decimal)s.Assists), games.Average(s => s.FieldGoalPct),
                    known.Count == 0 ? null : known.Average(s => s.TsPct), known.Count == 0 ? null : known.Average(s => s.NetRating));
            }).ToArray();
            return Compare(players[g.Key], forms[0], forms[1]);
        }));
    }

    private async Task<HotPlayersResponseDto> PlayersOverSeasons(int seasonId, int lastSeasonId, CancellationToken ct)
    {
        var now = await Season(seasonId);
        var before = (await Season(lastSeasonId)).ToDictionary(s => s.PlayerId);
        return Rank(now.Where(s => before.ContainsKey(s.PlayerId)).Select(s => Compare(s.Player, Form(s), Form(before[s.PlayerId]))));

        async Task<List<PlayerSeasonStats>> Season(int id) =>
            StoredGames.LatestPerPlayer(await db.PlayerSeasonStats.Where(s => s.SeasonId == id)
                .Include(s => s.Player).ThenInclude(p => p.Team).ToListAsync(ct)).Where(s => s.GamesPlayed >= 10).ToList();
        static PlayerForm Form(PlayerSeasonStats s) => new(s.GamesPlayed, s.PtsAvg, s.RebAvg, s.AstAvg, s.FgPct, s.TsPct, s.NetRating);
    }

    private static HotPlayerDto Compare(Player player, PlayerForm now, PlayerForm before)
    {
        var points = now.Points - before.Points;
        var rebounds = now.Rebounds - before.Rebounds;
        var assists = now.Assists - before.Assists;
        // Without advanced rows on both sides there is no change to measure, so neither moves the score.
        var tsPct = now.TsPct - before.TsPct ?? 0m;
        var netRating = now.NetRating - before.NetRating ?? 0m;
        return new HotPlayerDto
        {
            PlayerId = player.Id,
            PlayerName = $"{player.FirstName} {player.LastName}",
            Position = player.Position,
            JerseyNumber = player.JerseyNumber,
            Team = player.Team.ToDto(),
            HeatScore = Math.Round(points * 0.30m + tsPct * 5m + assists * 0.10m + netRating * 0.03m + rebounds * 0.08m, 3),
            GamesPlayed = now.Games,
            PtsAvg = Math.Round(now.Points, 1),
            RebAvg = Math.Round(now.Rebounds, 1),
            AstAvg = Math.Round(now.Assists, 1),
            FgPct = Math.Round(now.FgPct, 3),
            TsPct = Math.Round(now.TsPct ?? 0m, 3),
            NetRating = Math.Round(now.NetRating ?? 0m, 1),
            BaselinePtsAvg = Math.Round(before.Points, 1),
            BaselineRebAvg = Math.Round(before.Rebounds, 1),
            BaselineAstAvg = Math.Round(before.Assists, 1),
            BaselineFgPct = Math.Round(before.FgPct, 3),
            BaselineTsPct = Math.Round(before.TsPct ?? 0m, 3),
            BaselineNetRating = Math.Round(before.NetRating ?? 0m, 1),
            PtsDelta = Math.Round(points, 1),
            RebDelta = Math.Round(rebounds, 1),
            AstDelta = Math.Round(assists, 1),
            FgPctDelta = Math.Round(now.FgPct - before.FgPct, 3),
            TsPctDelta = Math.Round(tsPct, 3),
            NetRatingDelta = Math.Round(netRating, 1),
        };
    }

    private static HotPlayersResponseDto Rank(IEnumerable<HotPlayerDto> players)
    {
        var ordered = players.OrderByDescending(p => p.HeatScore).ToList();
        return new HotPlayersResponseDto
        {
            Hot = ordered.Where(p => p.HeatScore > 0).Take(25).ToList(),
            Cold = ordered.Where(p => p.HeatScore < 0).OrderBy(p => p.HeatScore).Take(25).ToList(),
        };
    }

    // ─── Teams ───

    private sealed record TeamForm(int Wins, int Losses, decimal WinPct, decimal Scored, decimal Allowed, decimal NetRating);

    private async Task<HotTeamsResponseDto> TeamsOverGames(int seasonId, int window, CancellationToken ct)
    {
        var finals = await StoredGames.Finals(db).Where(g => g.SeasonId == seasonId).OrderByDescending(g => g.Date).Scores().ToListAsync(ct);
        var teams = await db.Teams.AsNoTracking().ToListAsync(ct);
        return Rank(teams.Select(team => (Team: team, Games: finals.Where(g => g.Involves(team.Id)).ToList()))
            .Where(t => t.Games.Count >= window * 2)
            .Select(t => Compare(t.Team, Form(t.Team.Id, t.Games[..window]), Form(t.Team.Id, t.Games[window..]))));

        static TeamForm Form(int teamId, List<StoredGames.FinalScore> games)
        {
            var wins = games.Count(g => g.Winner == teamId);
            var scored = (decimal)games.Sum(g => g.For(teamId)) / games.Count;
            var allowed = (decimal)games.Sum(g => g.Against(teamId)) / games.Count;
            return new(wins, games.Count - wins, (decimal)wins / games.Count, scored, allowed, scored - allowed);
        }
    }

    private async Task<HotTeamsResponseDto> TeamsOverSeasons(int seasonId, int lastSeasonId, CancellationToken ct)
    {
        var now = await Standings(seasonId);
        var before = (await Standings(lastSeasonId)).ToDictionary(s => s.TeamId);
        return Rank(now.Where(s => before.ContainsKey(s.TeamId)).Select(s => Compare(s.Team, Form(s), Form(before[s.TeamId]))));

        Task<List<StandingsSnapshot>> Standings(int id) => db.StandingsSnapshots.Include(s => s.Team)
            .Where(s => s.SeasonId == id && s.SnapshotDate == db.StandingsSnapshots.Where(l => l.SeasonId == id).Max(l => l.SnapshotDate))
            .ToListAsync(ct);
        static TeamForm Form(StandingsSnapshot s) => new(s.Wins, s.Losses, s.WinPct, s.OffRating, s.DefRating, s.NetRating);
    }

    private static HotTeamDto Compare(Team team, TeamForm now, TeamForm before)
    {
        var winPct = now.WinPct - before.WinPct;
        var scored = now.Scored - before.Scored;
        var allowed = before.Allowed - now.Allowed; // fewer points allowed is better
        var netRating = now.NetRating - before.NetRating;
        return new HotTeamDto
        {
            Team = team.ToDto(),
            HeatScore = Math.Round(winPct * 6m + netRating * 0.15m + scored * 0.05m + allowed * 0.05m, 3),
            WindowWins = now.Wins,
            WindowLosses = now.Losses,
            WindowWinPct = Math.Round(now.WinPct, 3),
            WindowPtsScored = Math.Round(now.Scored, 1),
            WindowPtsAllowed = Math.Round(now.Allowed, 1),
            WindowNetRating = Math.Round(now.NetRating, 1),
            BaselineWinPct = Math.Round(before.WinPct, 3),
            BaselineOffRating = Math.Round(before.Scored, 1),
            BaselineDefRating = Math.Round(before.Allowed, 1),
            BaselineNetRating = Math.Round(before.NetRating, 1),
            WinPctDelta = Math.Round(winPct, 3),
            ScoringDelta = Math.Round(scored, 1),
            NetRatingDelta = Math.Round(netRating, 1),
        };
    }

    private static HotTeamsResponseDto Rank(IEnumerable<HotTeamDto> teams)
    {
        var ordered = teams.OrderByDescending(t => t.HeatScore).ToList();
        var half = ordered.Count / 2;
        return new HotTeamsResponseDto { Hot = ordered.Take(half).ToList(), Cold = ordered.Skip(half).Reverse().ToList() };
    }

    // ─── Scoring jumps ───

    /// <summary>
    /// GET /api/hot/scoring?window=5
    /// Every player whose points per game rose over the last 5 or 10 games played, against the games
    /// before those this season. A player needs at least as many earlier games as the window.
    /// </summary>
    [HttpGet("scoring")]
    public async Task<ActionResult<ScoringJumpsDto>> GetScoringJumps([FromQuery] int window = 5, CancellationToken ct = default)
    {
        if (window is not (5 or 10))
            return BadRequest(new { error = "window must be 5 or 10" });

        var seasonYear = StoredGames.CurrentSeasonYear();
        var cacheKey = $"hot_scoring_{seasonYear}_{window}";
        if (cache.TryGetValue(cacheKey, out ScoringJumpsDto? cached))
            return Ok(cached);

        var lines = await StoredGames.Appearances(db)
            .Where(s => !s.Game.Postseason && s.Game.Season.Year == seasonYear)
            .OrderByDescending(s => s.Game.Date).ThenByDescending(s => s.GameId)
            .Select(s => new { s.PlayerId, s.TeamId, s.Points, s.Game.Date })
            .ToListAsync(ct);

        var compared = lines.GroupBy(s => s.PlayerId)
            .Where(g => g.Count() >= window * 2)
            .Select(g =>
            {
                var recent = g.Take(window).ToList();
                var earlier = g.Skip(window).ToList();
                var points = recent.Sum(s => s.Points) / (decimal)recent.Count;
                var baseline = earlier.Sum(s => s.Points) / (decimal)earlier.Count;
                return new { PlayerId = g.Key, recent[0].TeamId, Earlier = earlier.Count, Points = points, Baseline = baseline, Delta = points - baseline };
            })
            .ToList();

        // Order on exact values. Rounding first would let ties decide the ranking.
        var risers = compared.Where(p => p.Delta > 0)
            .OrderByDescending(p => p.Delta).ThenByDescending(p => p.Points).ThenBy(p => p.PlayerId)
            .ToList();
        var riserIds = risers.Select(p => p.PlayerId).ToList();
        var teamIds = risers.Select(p => p.TeamId).Distinct().ToList();
        var names = await db.Players.Where(p => riserIds.Contains(p.Id))
            .Select(p => new { p.Id, p.FirstName, p.LastName })
            .ToDictionaryAsync(p => p.Id, p => $"{p.FirstName} {p.LastName}".Trim(), ct);
        var teams = await db.Teams.AsNoTracking().Where(t => teamIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);

        var result = new ScoringJumpsDto
        {
            Window = window,
            Through = lines.Count == 0 ? null : StoredGames.Day(lines[0].Date),
            Eligible = compared.Count,
            Players = risers.Select(p => new ScoringJumpDto
            {
                PlayerId = p.PlayerId,
                PlayerName = names[p.PlayerId],
                Team = teams[p.TeamId].ToDto(),
                GamesPlayed = window,
                BaselineGamesPlayed = p.Earlier,
                PtsAvg = StoredGames.Round(p.Points),
                BaselinePtsAvg = StoredGames.Round(p.Baseline),
                PtsDelta = StoredGames.Round(p.Delta),
            }).ToList(),
        };
        cache.Set(cacheKey, result, Life);
        return Ok(result);
    }
}
