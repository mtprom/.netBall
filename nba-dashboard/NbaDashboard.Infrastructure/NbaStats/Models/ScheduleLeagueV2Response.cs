namespace NbaDashboard.Infrastructure.NbaStats.Models;

// scheduleleaguev2: every game the league lists for a season, preseason through playoffs.
// The shape follows public descriptions of the endpoint and has not been checked live.
public class ScheduleLeagueV2Response
{
    public LeagueSchedule? LeagueSchedule { get; set; }
}

public class LeagueSchedule
{
    public string SeasonYear { get; set; } = string.Empty;
    public List<ScheduleDate> GameDates { get; set; } = [];
}

public class ScheduleDate
{
    // "01/17/2026 00:00:00"
    public string GameDate { get; set; } = string.Empty;
    public List<ScheduleGame> Games { get; set; } = [];
}

public class ScheduleGame
{
    public string GameId { get; set; } = string.Empty;
}
