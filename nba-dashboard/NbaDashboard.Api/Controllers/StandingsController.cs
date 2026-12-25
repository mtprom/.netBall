using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Queries;
using NbaDashboard.Core;
using NbaDashboard.Infrastructure.Data;

namespace NbaDashboard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class StandingsController(AppDbContext db) : ControllerBase
{
    /// <summary>
    /// GET /api/standings?season=2025
    /// Returns latest standings snapshot for all teams in the given season (defaults to current).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<StandingsDto>>> GetStandings(
        [FromQuery] int? season, CancellationToken ct)
    {
        int seasonYear = season ?? StoredGames.CurrentSeasonYear();

        var seasonEntity = await db.Seasons
            .FirstOrDefaultAsync(s => s.Year == seasonYear, ct);
        if (seasonEntity == null)
            return Ok(new List<StandingsDto>());

        // Get the latest snapshot date for this season
        var latestDate = await db.StandingsSnapshots
            .Where(s => s.SeasonId == seasonEntity.Id)
            .MaxAsync(s => (DateTime?)s.SnapshotDate, ct);

        if (latestDate == null)
            return Ok(new List<StandingsDto>());

        // Get all team standings for that latest date
        var snapshots = await db.StandingsSnapshots
            .Where(s => s.SeasonId == seasonEntity.Id && s.SnapshotDate == latestDate.Value)
            .Include(s => s.Team)
            .OrderBy(s => s.ConfRank)
            .ToListAsync(ct);

        // The snapshot is taken before that date's own games are played.
        var finals = await StoredGames.Finals(db)
            .Where(g => g.SeasonId == seasonEntity.Id && !g.Postseason && g.Date < latestDate.Value)
            .OrderBy(g => g.Date).ThenBy(g => g.Id)
            .Scores().ToListAsync(ct);

        var syncKeys = new[] { $"standings_{NbaCalendar.SeasonLabel(seasonYear)}_{latestDate.Value:yyyy-MM-dd}", $"standings_complete_{seasonYear}" };
        var updatedAt = await db.SyncStates
            .Where(s => syncKeys.Contains(s.Key))
            .MaxAsync(s => (DateTime?)s.UpdatedAt, ct);

        var result = snapshots.Select(s =>
        {
            var form = StoredGames.FormFor(s.TeamId, s.Wins, s.Losses, finals);
            return new StandingsDto
            {
                Team = s.Team.ToDto(),
                Conference = s.Team.Conference,
                Wins = s.Wins,
                Losses = s.Losses,
                WinPct = s.WinPct,
                ConfRank = s.ConfRank,
                DivRank = s.DivRank,
                HomeRecord = s.HomeRecord,
                AwayRecord = s.AwayRecord,
                Last10 = s.Last10,
                Streak = s.Streak,
                OffRating = s.OffRating,
                DefRating = s.DefRating,
                NetRating = s.NetRating,
                Pace = s.Pace,
                LastSeven = form?.LastSeven,
                Through = form?.Through,
                UpdatedAt = updatedAt is { } at ? StoredGames.Utc(at) : null,
            };
        }).ToList();

        return Ok(result);
    }
}
