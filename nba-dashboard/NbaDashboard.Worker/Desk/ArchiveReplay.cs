using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Worker.Desk;

// Private reconstruction only. Never run Tick or use a season log inferred from the same boxes.
public static class ArchiveReplay
{
    public record Line(int PlayerId, string Name, int TeamId, int Points, decimal? Minutes, bool Advanced);
    public record Box(string Id, bool Ready, int HomeId, int AwayId, int Home, int Away,
        string HomeName, string AwayName, string? HomeCity, string? AwayCity, string? HomeCode, string? AwayCode, Line[]? Players);
    public record Night(DateOnly Day, bool Confirmed, Box[] Games);

    public static PublishedEdition Build(Night night)
    {
        var day = night.Day.AddDays(1);
        var boxes = night.Games;
        var list = Shortlist.Unconfirmed(day);
        if (night.Confirmed && boxes.Length > 0 && boxes.All(Eligible) &&
            boxes.SelectMany(b => new[] { b.HomeId, b.AwayId }).Distinct().Count() == 2 * boxes.Length)
        {
            var finals = boxes.Select(b => new FinalScore(b.Id,b.HomeId,b.Home,b.AwayId,b.Away)).ToArray();
            list = MorningPaper.Select(day, finals, boxes.Select(b => GameFor(night.Day,b)).ToArray());
        }
        if (list.Reason != null || list.Schedule == EditionSchedule.Unconfirmed)
            list = new Shortlist(day, "Archive incomplete", [], Finals: [],
                Reason: "The archives could not confirm a complete regular-season slate and its box scores for this date.");
        list = list with { Note = "Reconstructed from Moore v570 and Walsh v238. Original availability is unknown. Single-game stories only." };
        var edition = new Edition(list, EditionStore.VersionOf(list), "auto", "preview");
        return EditionStore.Public(edition, EditionSource.Nba, reconstructed: true, archive: true);
    }

    private static bool Eligible(Box b) =>
        b.Ready && b.Id.Length == 10 && b.Id.StartsWith("002", StringComparison.Ordinal) && b.Id.All(char.IsAsciiDigit)
        && b.HomeId > 0 && b.AwayId > 0 && !string.IsNullOrWhiteSpace(b.HomeCity) && !string.IsNullOrWhiteSpace(b.AwayCity)
        && b.Players is { Length: > 0 } rows && rows.All(p => p.Advanced && p.Minutes > 0 && p.PlayerId > 0 && !string.IsNullOrWhiteSpace(p.Name));

    private static Game GameFor(DateOnly date, Box b) => new()
    {
        Id = b.Id, Date = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), Status = "Final",
        HomeTeamId = b.HomeId, VisitorTeamId = b.AwayId, HomeScore = b.Home, VisitorScore = b.Away,
        HomeTeam = new Team { Id=b.HomeId, Name=b.HomeName, City=b.HomeCity!, Abbreviation=b.HomeCode ?? "" },
        VisitorTeam = new Team { Id=b.AwayId, Name=b.AwayName, City=b.AwayCity!, Abbreviation=b.AwayCode ?? "" },
        PlayerGameStats = b.Players!.Select(p => new PlayerGameStats {
            GameId=b.Id, PlayerId=p.PlayerId, Player=new Player { Id=p.PlayerId, FirstName=p.Name },
            TeamId=p.TeamId, Minutes=p.Minutes!.Value, Points=p.Points }).ToList(),
        PlayerGameAdvanced = b.Players!.Where(p => p.Advanced).Select(p => new PlayerGameAdvanced {
            GameId=b.Id, PlayerId=p.PlayerId, TeamId=p.TeamId }).ToList()
    };

    public static void Run(TextReader input, TextWriter output)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        while (input.ReadLine() is { } row)
        {
            var night = JsonSerializer.Deserialize<Night>(row, json) ?? throw new InvalidDataException();
            output.WriteLine(JsonSerializer.Serialize(Build(night), json));
        }
    }
}
