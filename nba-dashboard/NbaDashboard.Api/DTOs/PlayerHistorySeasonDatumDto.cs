namespace NbaDashboard.Api.DTOs;

public class PlayerHistorySeasonDatumDto : PlayerHistoryAveragesDto
{
    public int SeasonYear { get; set; }
    public string SeasonLabel { get; set; } = string.Empty;
}
