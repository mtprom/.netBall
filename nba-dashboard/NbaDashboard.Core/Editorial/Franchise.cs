using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// The database keeps only today's team names. These are the names used since 1996-97, with the
// last season of each. src/lib/franchise.ts holds the same list for the site, and a test compares them.
public static class Franchise
{
    public static readonly (int Team, int Through, string City, string Name, string Abbreviation)[] Former =
    [
        (1610612764, 1996, "Washington", "Bullets", "WSB"),
        (1610612763, 2000, "Vancouver", "Grizzlies", "VAN"),
        (1610612760, 2007, "Seattle", "SuperSonics", "SEA"),
        (1610612751, 2011, "New Jersey", "Nets", "NJN"),
        (1610612746, 2014, "Los Angeles", "Clippers", "LAC"),
        (1610612766, 2001, "Charlotte", "Hornets", "CHH"),
        (1610612766, 2013, "Charlotte", "Bobcats", "CHA"),
        (1610612740, 2004, "New Orleans", "Hornets", "NOH"),
        (1610612740, 2006, "New Orleans/Oklahoma City", "Hornets", "NOK"),
        (1610612740, 2012, "New Orleans", "Hornets", "NOH"),
    ];

    public static Team In(int season, Team team) =>
        Former.Where(f => f.Team == team.Id && season <= f.Through).Select(f => new Team
            { Id = team.Id, City = f.City, Name = f.Name, Abbreviation = f.Abbreviation }).FirstOrDefault() ?? team;
}
