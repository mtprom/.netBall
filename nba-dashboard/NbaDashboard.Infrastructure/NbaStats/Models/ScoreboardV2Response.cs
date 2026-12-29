namespace NbaDashboard.Infrastructure.NbaStats.Models;

// scoreboardv2 returns the classic v2 envelope with multiple resultSets:
// "GameHeader" — one row per game: GAME_ID, GAME_STATUS_TEXT, HOME_TEAM_ID, VISITOR_TEAM_ID, ARENA_NAME, etc.
// "LineScore" — one row per team per game: GAME_ID, TEAM_ID, PTS, etc.

public class ScoreboardV2Response
{
    public List<ScoreboardResultSet> ResultSets { get; set; } = [];

    /// <summary>Null when the response has no such table, which is not the same as an empty one.</summary>
    public List<ScoreboardRow>? Rows(string table) => ResultSets.FirstOrDefault(set => set.Name == table) is { } set
        ? set.RowSet.Select(cells => new ScoreboardRow(set.Headers, cells)).ToList() : null;
}

/// <summary>One row, read by column name.</summary>
public sealed record ScoreboardRow(List<string> Headers, List<System.Text.Json.JsonElement> Cells)
{
    private System.Text.Json.JsonElement? Cell(string column) =>
        Headers.IndexOf(column) is >= 0 and var i && Cells[i].ValueKind != System.Text.Json.JsonValueKind.Null ? Cells[i] : null;

    /// <summary>Empty when the column is missing or null.</summary>
    public string Text(string column) => Cell(column)?.GetString() ?? "";
    /// <summary>For a column the answer cannot be read without. Its absence means the format changed.</summary>
    public string Required(string column) => Headers.Contains(column) ? Text(column) : throw new FormatException($"The scoreboard has no {column} column.");
    public int? Number(string column) => Cell(column)?.GetInt32();
    public int Id(string column) => Number(column) ?? throw new FormatException($"The scoreboard has a row without {column}.");
}

public static class ScoreboardStatus
{
    /// <summary>True when GAME_STATUS_TEXT says the game was postponed or canceled that night.</summary>
    public static bool CalledOff(string text) => new[] { "PPD", "Postponed", "Cancel" }
        .Any(word => text.Trim().StartsWith(word, StringComparison.OrdinalIgnoreCase));
}

public class ScoreboardResultSet
{
    public string Name { get; set; } = string.Empty;
    public List<string> Headers { get; set; } = [];
    public List<List<System.Text.Json.JsonElement>> RowSet { get; set; } = [];
}
