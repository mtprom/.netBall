namespace NbaDashboard.Api.DTOs;

public class PlayerHistorySplitDto : PlayerHistoryAveragesDto
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}
