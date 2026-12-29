using System.Text.Json.Serialization;

namespace NbaDashboard.Api.DTOs;

public class GameDto
{
    public string Id { get; set; } = string.Empty;
    public string Date { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int HomeTeamId { get; set; }
    public int VisitorTeamId { get; set; }
    public int HomeScore { get; set; }
    public int VisitorScore { get; set; }
    public string Arena { get; set; } = string.Empty;

    /// <summary>UTC. Left out unless the live feed gives one. Date then says when, with midnight Eastern for no time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? Tipoff { get; set; }

    /// <summary>Left out when the feed does not say.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? NeutralSite { get; set; }
}
