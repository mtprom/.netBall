namespace NbaDashboard.Api.DTOs;

/// <summary>Regular-season per-game averages worked out from stored finals.</summary>
public class TeamSeasonAveragesDto
{
    public int TeamId { get; set; }
    public int GamesPlayed { get; set; }
    public int Wins { get; set; }
    public int Losses { get; set; }

    /// <summary>Null when the team has no finals to average.</summary>
    public decimal? Points { get; set; }
    public decimal? Allowed { get; set; }

    /// <summary>Averaged over BoxScoreGames, not GamesPlayed. Null when no player rows are stored.</summary>
    public decimal? Rebounds { get; set; }
    public decimal? Assists { get; set; }

    /// <summary>How many of GamesPlayed have player rows. Lower than GamesPlayed when box scores are missing.</summary>
    public int BoxScoreGames { get; set; }

    /// <summary>Date of the latest final counted (yyyy-MM-dd). Earlier than LastPlayed when a played game is not stored yet.</summary>
    public string? Through { get; set; }

    /// <summary>
    /// Date of the team's last game (yyyy-MM-dd), for counting days of rest. Null when the team has not
    /// played, or when a later game could have been missed.
    /// </summary>
    public string? LastPlayed { get; set; }
}
