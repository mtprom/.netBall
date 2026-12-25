using NbaDashboard.Core;

namespace NbaDashboard.Api.Queries;

/// <summary>Limits on what a visitor can ask for. Each answer is cached by its input, so the inputs must be bounded.</summary>
public static class PublicInput
{
    public const int MaxTeams = 30;
    public const int MaxSearchLength = 60;
    private const int FirstNbaSeason = 1946;

    /// <summary>Distinct ids in order, or null with the reason.</summary>
    public static SortedSet<int>? TeamIds(string? text, out string error)
    {
        error = "";
        var ids = new SortedSet<int>();
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, out var id))
            {
                error = "teamIds must be comma-separated numbers";
                return null;
            }
            ids.Add(id);
        }
        if (ids.Count is > 0 and <= MaxTeams) return ids;
        error = $"teamIds must name 1 to {MaxTeams} teams";
        return null;
    }

    /// <summary>Null when the range is usable. One season ahead is allowed, for a browser whose clock runs fast.</summary>
    public static string? SeasonRangeError(int from, int to)
    {
        if (from > to) return "fromSeason must be <= toSeason";
        var last = NbaCalendar.CurrentSeason() + 1;
        return from < FirstNbaSeason || to > last ? $"seasons must be between {FirstNbaSeason} and {last}" : null;
    }
}
