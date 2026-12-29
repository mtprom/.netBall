namespace NbaDashboard.Api.DTOs;

/// <summary>
/// A stored final, or a game the live feed says has started. Anything the source cannot fill is null or
/// empty. Points by period are sent only when they add up to the score.
/// </summary>
public class GameDetailDto
{
    public string Id { get; set; } = string.Empty;

    /// <summary>The NBA's calendar date (yyyy-MM-dd), not a moment in time.</summary>
    public string GameDate { get; set; } = string.Empty;
    public string Status { get; set; } = "Final";
    public DateTime? Tipoff { get; set; }
    public string Arena { get; set; } = string.Empty;
    public bool? NeutralSite { get; set; }
    public int HomeTeamId { get; set; }
    public int VisitorTeamId { get; set; }
    public int HomeScore { get; set; }
    public int VisitorScore { get; set; }
    public int? Period { get; set; }
    public string? Clock { get; set; }

    /// <summary>Overtime periods, or null when the stored player minutes cannot prove a number.</summary>
    public int? Overtimes { get; set; }
    public List<int> HomePeriods { get; set; } = [];
    public List<int> VisitorPeriods { get; set; } = [];
    public List<PlayerGameStatsDto> HomePlayers { get; set; } = [];
    public List<PlayerGameStatsDto> VisitorPlayers { get; set; } = [];

    /// <summary>
    /// Both teams' averages entering this game, home first. Null unless each team's stored finals match
    /// its official record, because a missing game would change the numbers.
    /// </summary>
    public List<TeamSeasonAveragesDto>? Pregame { get; set; }

    /// <summary>When this result was stored, or when the live feed last answered (UTC).</summary>
    public DateTime? UpdatedAt { get; set; }
}
