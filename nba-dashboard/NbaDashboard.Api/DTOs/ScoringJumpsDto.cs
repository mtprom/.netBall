namespace NbaDashboard.Api.DTOs;

public class ScoringJumpsDto
{
    public int Window { get; set; }

    /// <summary>Date of the latest game counted (yyyy-MM-dd).</summary>
    public string? Through { get; set; }

    /// <summary>Players with enough games to compare, whether or not their scoring rose.</summary>
    public int? Eligible { get; set; }

    /// <summary>Every player whose scoring rose, largest rise first.</summary>
    public List<ScoringJumpDto> Players { get; set; } = [];
}

public class ScoringJumpDto
{
    public int PlayerId { get; set; }
    public string PlayerName { get; set; } = string.Empty;
    public TeamDto Team { get; set; } = null!;
    public int GamesPlayed { get; set; }
    public int BaselineGamesPlayed { get; set; }
    public decimal PtsAvg { get; set; }
    public decimal BaselinePtsAvg { get; set; }
    public decimal PtsDelta { get; set; }
}
