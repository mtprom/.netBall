namespace NbaDashboard.Api.DTOs;

public class PlayerHistoryHighlightsDto
{
    public PlayerHistoryGameDto? HighestPoints { get; set; }
    public PlayerHistoryGameDto? HighestRebounds { get; set; }
    public PlayerHistoryGameDto? HighestAssists { get; set; }
    public PlayerHistoryGameDto? BestEfficiency { get; set; }
    public PlayerHistoryGameDto? WorstShooting { get; set; }
    public PlayerHistoryGameDto? BestPlusMinus { get; set; }
    public PlayerHistoryGameDto? WorstPlusMinus { get; set; }
}
