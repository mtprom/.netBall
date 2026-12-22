namespace NbaDashboard.Api.DTOs;

/// <summary>One stored final. GameDate is the NBA's calendar date (yyyy-MM-dd), not a moment in time.</summary>
public class GameResultDto
{
    public string Id { get; set; } = string.Empty;
    public string GameDate { get; set; } = string.Empty;
    public string Status { get; set; } = "Final";
    public int HomeTeamId { get; set; }
    public int VisitorTeamId { get; set; }
    public int HomeScore { get; set; }
    public int VisitorScore { get; set; }

    /// <summary>Overtime periods, or null when the stored player minutes cannot prove a number.</summary>
    public int? Overtimes { get; set; }
}

/// <summary>Every stored final for one date, and whether that is all of them.</summary>
public class SlateResultsDto
{
    public string GameDate { get; set; } = string.Empty;

    /// <summary>
    /// "complete": every listed game is stored. "partial": some are not. "unknown": no usable list of
    /// that date's games is stored, so nothing can be said about missing ones.
    /// </summary>
    public string Coverage { get; set; } = "unknown";

    /// <summary>Games listed for the date, without postponed ones. Null when coverage is unknown.</summary>
    public int? Expected { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public List<GameResultDto> Games { get; set; } = [];
}

/// <summary>A team's latest finals this season, newest first.</summary>
public class TeamRecentDto
{
    public int TeamId { get; set; }
    public int SeasonYear { get; set; }
    public List<GameResultDto> Games { get; set; } = [];
}
