using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// A line worth looking up. The list is fixed and ordered, and a game gets only the first one it
// reaches, so no comparison is ever picked because it makes a better claim.
public sealed record Milestone(int Points, int Rebounds, int Assists, string Games, bool OneTeam = false)
{
    public static readonly Milestone[] All =
    [
        new(80, 0, 0, "80-point game"),
        new(70, 0, 0, "70-point game"),
        new(60, 0, 0, "60-point game"),
        // Not called a triple-double, because one can also come from steals or blocks.
        new(50, 10, 10, "50-point game with 10 rebounds and 10 assists"),
        new(40, 10, 10, "40-point game with 10 rebounds and 10 assists"),
        new(40, 20, 0, "40-point, 20-rebound game"),
        new(40, 15, 0, "40-point, 15-rebound game"),
        new(40, 0, 15, "40-point, 15-assist game"),
        new(30, 20, 0, "30-point, 20-rebound game"),
        new(30, 0, 20, "30-point, 20-assist game"),
        new(50, 0, 0, "50-point game"),
        // Someone in the league does this most weeks, so it is looked up for the player's own team.
        new(40, 0, 0, "40-point game", OneTeam: true),
    ];

    public bool PointsOnly => Rebounds == 0 && Assists == 0;
    public string Plural => Games.Contains(" game with ") ? Games.Replace(" game with ", " games with ") : Games + "s";

    public static Milestone? Of(PlayerLine line) => All.FirstOrDefault(m => m.ReachedBy(line));
    public bool ReachedBy(PlayerLine line) => line.Points >= Points &&
        (PointsOnly || (line.Rebounds >= Rebounds && line.Assists >= Assists));
    // A big enough scoring game whose other numbers are missing could be the one being looked for.
    public bool Unknown(PlayerLine line) => !PointsOnly && line.Points >= Points && (line.Rebounds is null || line.Assists is null);
}

// The sentence under a big game that names the most recent earlier one like it. The caller has
// checked every regular-season game in between. Regular season only, so the words always say so.
public static class LastTime
{
    // Earlier holds every line that reached the milestone on the latest date anyone did, each with
    // its game. It is empty when nobody has since the first stored season.
    public static string? Tell(Milestone milestone, PlayerLine featured, int thatNight, Game tonight,
        IReadOnlyList<(PlayerLine Line, Game Game)> earlier)
    {
        var (team, opponent) = Sides(tonight, featured.TeamId);
        if (Name(tonight, featured) is not { } name) return null;
        var place = milestone.OneTeam ? $" for {The(team, opponent)}" : "";
        var numbers = milestone.PointsOnly ? "" : $"{name} had {Numbers(milestone, featured)}. ";
        var claim = thatNight == 1 ? $"This was the first regular-season {milestone.Games}{place}"
            : $"This was one of {Word(thatNight)} regular-season {milestone.Plural}{place} that night, the first";
        // A team may have joined the league since, so only the whole league can go back this far.
        if (earlier.Count == 0)
            return milestone.OneTeam ? null : $"{numbers}{claim} since at least 1996-97, the earliest season on file.";
        var date = StoryArticle.Day(earlier[0].Line.Date);
        if (earlier.Count > 2) return $"{numbers}{claim} since {date}, when {Word(earlier.Count)} players did it.";
        var told = earlier.OrderByDescending(e => e.Line.Points).ThenBy(e => e.Line.PlayerId).Select(e =>
        {
            var (own, other) = Sides(e.Game, e.Line.TeamId);
            return (Name: Name(e.Game, e.Line), Numbers: Numbers(milestone, e.Line), // A game for one team already names it, unless the team had another name then.
                Teams: $"{($" for {The(own, other)}" is var then && then == place ? "" : then)} against {The(other, own)}");
        }).ToArray();
        if (told.Any(t => t.Name == null)) return null;
        if (told is [var only])
            return earlier[0].Line.PlayerId == featured.PlayerId
                ? $"{numbers}{claim} since his own {only.Numbers}{only.Teams} on {date}."
                : $"{numbers}{claim} since {date}, when {only.Name} had {only.Numbers}{only.Teams}.";
        return $"{numbers}{claim} since {date}, when {told[0].Name} had {told[0].Numbers}{told[0].Teams}, and {told[1].Name} had {told[1].Numbers}{told[1].Teams}.";
    }

    private static string Numbers(Milestone milestone, PlayerLine line)
    {
        string[] parts = [$"{line.Points} points", .. milestone.Rebounds > 0 ? [$"{line.Rebounds} rebounds"] : Array.Empty<string>(),
            .. milestone.Assists > 0 ? [$"{line.Assists} assists"] : Array.Empty<string>()];
        return parts.Length == 3 ? $"{parts[0]}, {parts[1]} and {parts[2]}" : string.Join(" and ", parts);
    }

    // Boston, but the Los Angeles Lakers.
    internal static string The(Team team, Team other) =>
        StoryArticle.Label(team, other) is var label && label == team.City.Trim() ? label : $"the {label}";

    private static string Word(int count) => count switch
        { 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine", _ => $"{count}" };

    private static (Team Own, Team Other) Sides(Game game, int team) =>
        team == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);

    private static string? Name(Game game, PlayerLine line) =>
        game.PlayerGameStats.SingleOrDefault(p => p.PlayerId == line.PlayerId) is { Player: not null } row &&
        StoryArticle.Name(row) is { Length: > 0 } name ? name : null;
}
