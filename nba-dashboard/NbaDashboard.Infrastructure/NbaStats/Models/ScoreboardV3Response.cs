using System.Globalization;
using System.Text.Json;

namespace NbaDashboard.Infrastructure.NbaStats.Models;

// scoreboardv3 lists the same games as scoreboardv2 in nested objects. The older address answers a day
// without games with an error, so this one settles it.
public class ScoreboardV3Response
{
    public Board? Scoreboard { get; set; }

    public class Board
    {
        public string GameDate { get; set; } = string.Empty;
        public List<Game>? Games { get; set; }
    }

    public class Game
    {
        public string GameId { get; set; } = string.Empty;
        public int GameStatus { get; set; }
        public string GameStatusText { get; set; } = string.Empty;
        public Side HomeTeam { get; set; } = new();
        public Side AwayTeam { get; set; } = new();
    }

    public class Side
    {
        public int TeamId { get; set; }
        public int Score { get; set; }
    }

    /// <summary>The two tables the morning paper reads, in the older layout.</summary>
    public ScoreboardV2Response AsV2(DateOnly date)
    {
        if (Scoreboard?.Games is not { } games || Scoreboard.GameDate != date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            throw new InvalidDataException("The scoreboard has no games list for this date.");
        static List<JsonElement> Row(params object[] cells) => cells.Select(c => JsonSerializer.SerializeToElement(c)).ToList();
        return new()
        {
            ResultSets =
            [
                new()
                {
                    Name = "GameHeader",
                    Headers = ["GAME_DATE_EST", "GAME_ID", "GAME_STATUS_ID", "GAME_STATUS_TEXT", "HOME_TEAM_ID", "VISITOR_TEAM_ID"],
                    RowSet = games.Select(g => Row(Scoreboard.GameDate, g.GameId, g.GameStatus, g.GameStatusText, g.HomeTeam.TeamId, g.AwayTeam.TeamId)).ToList()
                },
                new()
                {
                    Name = "LineScore",
                    Headers = ["GAME_ID", "TEAM_ID", "PTS"],
                    RowSet = games.SelectMany(g => new[] { g.AwayTeam, g.HomeTeam }.Select(t => Row(g.GameId, t.TeamId, t.Score))).ToList()
                }
            ]
        };
    }
}
