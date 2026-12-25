using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using NbaDashboard.Api.DTOs;
using NbaDashboard.Api.Queries;
using NbaDashboard.Core;
using NbaDashboard.Infrastructure.Data;
using FinalScore = NbaDashboard.Api.Queries.StoredGames.FinalScore;

namespace NbaDashboard.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HistoryController(AppDbContext db, IMemoryCache cache) : ControllerBase
{
    private static readonly Dictionary<int, string> SeasonAnnotations = new()
    {
        [1998] = "lockout",
        [2011] = "lockout",
        [2019] = "bubble",
    };

    private static readonly int[] HeatmapMonths = [10, 11, 12, 1, 2, 3, 4];

    /// <summary>Regular-season finals for one team, or for the whole league, where "wins" are home wins.</summary>
    [HttpGet]
    public async Task<ActionResult<HistoryResponseDto>> GetHistory(
        [FromQuery] int? teamId,
        [FromQuery] int fromSeason = 1996,
        [FromQuery(Name = "toSeason")] int? lastSeason = null,
        CancellationToken ct = default)
    {
        var toSeason = lastSeason ?? StoredGames.CurrentSeasonYear();
        if (PublicInput.SeasonRangeError(fromSeason, toSeason) is { } error)
            return BadRequest(new { error });

        var cacheKey = $"history_{teamId ?? 0}_{fromSeason}_{toSeason}";
        if (cache.TryGetValue(cacheKey, out HistoryResponseDto? cached))
            return Ok(cached);

        var today = DateTime.UtcNow.Date;
        var league = StoredGames.Finals(db)
            .Where(g => !g.Postseason && g.Date.Date <= today && g.Season.Year >= fromSeason && g.Season.Year <= toSeason);
        // Newest first, so equal games always come out in the same order.
        var games = await league.Where(g => teamId == null || g.HomeTeamId == teamId || g.VisitorTeamId == teamId)
            .OrderByDescending(g => g.Date).ThenBy(g => g.Id).Scores().ToListAsync(ct);
        var seasons = games.GroupBy(g => g.Season).OrderBy(g => g.Key).ToDictionary(g => g.Key, g => g.ToList());
        bool Won(FinalScore g) => g.Winner == (teamId ?? g.HomeTeamId);

        var result = new HistoryResponseDto
        {
            Metrics = new()
            {
                TotalGames = games.Count,
                SeasonsCovered = seasons.Count,
                AvgMarginOfVictory = games.Count == 0 ? 0 : Math.Round(games.Average(g => g.Margin), 1),
            },
            SeasonBarData = Enumerable.Range(fromSeason, toSeason - fromSeason + 1).Select(year => new SeasonBarDatumDto
            {
                SeasonYear = year,
                SeasonLabel = NbaCalendar.SeasonLabel(year),
                GameCount = seasons.GetValueOrDefault(year)?.Count ?? 0,
                Annotation = SeasonAnnotations.GetValueOrDefault(year),
            }).ToList(),
            HeatmapData = seasons.SelectMany(season => HeatmapMonths.Select(month =>
            {
                var played = season.Value.Where(g => g.Date.Month == month).ToList();
                var wins = played.Count(Won);
                return new HeatmapCellDto
                {
                    SeasonYear = season.Key,
                    Month = month,
                    Wins = wins,
                    Losses = played.Count - wins,
                    WinPct = Share(wins, played.Count),
                };
            })).ToList(),
            SeasonStats = seasons.Select(season => SeasonStats(teamId, season.Key, season.Value)).ToList(),
            ClosestGames = games.OrderBy(g => g.Margin).ThenByDescending(g => g.Date).Take(20).Select(ToDto).ToList(),
            BlowoutGames = games.Where(g => g.Margin >= 20).OrderByDescending(g => g.Margin).ThenByDescending(g => g.Date)
                .Take(20).Select(ToDto).ToList(),
            BestWorstGames = teamId == null ? null : new()
            {
                LargestWin = First(games.Where(Won).OrderByDescending(g => g.Margin)),
                LargestLoss = First(games.Where(g => !Won(g)).OrderByDescending(g => g.Margin)),
                HighestScoringGame = First(games.OrderByDescending(g => g.Total)),
                LowestScoringGame = First(games.OrderBy(g => g.Total)),
            },
            LeaguePlacement = teamId is { } selected && fromSeason == toSeason
                ? await Placement(selected, fromSeason, await league.Scores().ToListAsync(ct), ct) : null,
        };

        // An unknown team has no games. Keeping its empty answer would let any number fill the cache.
        if (games.Count > 0)
            cache.Set(cacheKey, result, TimeSpan.FromMinutes(5));
        return Ok(result);
    }

    private static SeasonStatDatumDto SeasonStats(int? teamId, int year, List<FinalScore> games)
    {
        var stats = new SeasonStatDatumDto
        {
            SeasonYear = year,
            SeasonLabel = NbaCalendar.SeasonLabel(year),
            GameCount = games.Count,
            CloseGames = games.Count(g => g.Margin <= 5),
            ModerateGames = games.Count(g => g.Margin is > 5 and < 20),
            BlowoutGames = games.Count(g => g.Margin >= 20),
        };
        var homeWins = games.Count(g => g.Winner == g.HomeTeamId && g.Winner == (teamId ?? g.Winner));
        if (teamId is { } team)
        {
            var wins = games.Count(g => g.Winner == team);
            stats.WinPct = Share(wins, games.Count);
            // Where the wins came from, so these two add up to one.
            stats.HomeWinPct = Share(homeWins, wins) ?? 0;
            stats.AwayWinPct = Share(wins - homeWins, wins) ?? 0;
        }
        else
        {
            stats.AvgTotalPoints = Math.Round(games.Average(g => g.Total), 1);
            stats.LeagueHomeWinPct = Share(homeWins, games.Count);
        }
        return stats;
    }

    /// <summary>Every team's record in one season, ranked. Null when the selected team did not play.</summary>
    private async Task<LeaguePlacementDto?> Placement(int selected, int year, List<FinalScore> league, CancellationToken ct)
    {
        var teams = await db.Teams.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var ranked = league.SelectMany(g => new[] { (Team: g.HomeTeamId, Game: g), (Team: g.VisitorTeamId, Game: g) })
            .GroupBy(r => r.Team, r => r.Game)
            .Select(own =>
            {
                var (team, count, wins) = (teams[own.Key], own.Count(), own.Count(g => g.Winner == own.Key));
                return new LeaguePlacementTeamDto
                {
                    TeamId = team.Id,
                    TeamName = team.FullName,
                    Abbreviation = team.Abbreviation,
                    Conference = team.Conference,
                    Wins = wins,
                    Losses = count - wins,
                    GameCount = count,
                    WinPct = Math.Round((double)wins / count, 3),
                };
            })
            .OrderByDescending(t => t.WinPct).ThenByDescending(t => t.Wins).ThenBy(t => t.Abbreviation)
            .ToList();
        for (var i = 0; i < ranked.Count; i++)
        {
            ranked[i].LeagueRank = i + 1;
            ranked[i].ConferenceRank = ranked.Take(i + 1).Count(t => t.Conference == ranked[i].Conference);
        }

        return ranked.Find(t => t.TeamId == selected) is not { } own ? null : new LeaguePlacementDto
        {
            SeasonYear = year,
            SeasonLabel = NbaCalendar.SeasonLabel(year),
            SelectedTeamId = selected,
            SelectedLeagueRank = own.LeagueRank,
            SelectedConferenceRank = own.ConferenceRank,
            SelectedConference = own.Conference,
            Teams = ranked,
        };
    }

    private static double? Share(int part, int whole) => whole == 0 ? null : Math.Round((double)part / whole, 3);

    private static HistoryGameDto? First(IEnumerable<FinalScore> games) => games.Select(ToDto).FirstOrDefault();

    private static HistoryGameDto ToDto(FinalScore g) => new()
    {
        Id = g.Id,
        Date = StoredGames.Day(g.Date),
        SeasonYear = g.Season,
        Month = g.Date.Month,
        HomeTeamId = g.HomeTeamId,
        AwayTeamId = g.VisitorTeamId,
        HomeScore = g.HomeScore,
        AwayScore = g.VisitorScore,
    };
}
