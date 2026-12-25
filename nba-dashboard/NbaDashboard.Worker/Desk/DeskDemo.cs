using System.Globalization;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Worker.Desk;

public static class DeskDemo
{
    public static (FinalScore[] Scores, Game[] Games) Fixture(DateOnly date, bool incomplete = false)
    {
        var providerDate = date.AddDays(-1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        // Freeze the fictional snapshot before the 06:30 Chicago draft, including entity defaults.
        var snapshot = date.ToDateTime(new TimeOnly(11, 0), DateTimeKind.Utc);
        var games = new List<Game>();
        var scores = new List<FinalScore>();
        void Add(string id, string home, string away, string name, int high, int total, int opponent)
        {
            var h = games.Count * 2 + 1;
            var game = new Game { Id = id, Status = "Final", Date = providerDate, IngestedAt = snapshot,
                HomeTeamId = h, VisitorTeamId = h + 1, HomeScore = total, VisitorScore = opponent,
                HomeTeam = new() { Abbreviation = home, UpdatedAt = snapshot },
                VisitorTeam = new() { Abbreviation = away, UpdatedAt = snapshot } };
            foreach (var team in new[] { h, h + 1 })
            {
                var first = team == h ? high : 20;
                var rest = (team == h ? total : opponent) - first;
                for (var i = 0; i < 5; i++)
                {
                    var player = team * 10 + i;
                    game.PlayerGameStats.Add(new() { TeamId = team, PlayerId = player,
                        Player = new() { FirstName = i == 0 && team == h ? name : "Sample", UpdatedAt = snapshot },
                        Minutes = 48, Points = i == 0 ? first : rest / 4 + (i <= rest % 4 ? 1 : 0) });
                    game.PlayerGameAdvanced.Add(new() { TeamId = team, PlayerId = player });
                }
            }
            games.Add(game);
            scores.Add(new(id, h, total, h + 1, opponent));
        }
        Add("002demo001", "FOX", "OAK", "Sam Rivers", 54, 102, 98);
        Add("002demo002", "ELM", "BAY", "Alex Lake", 51, 116, 107);
        Add("002demo003", "ASH", "SEA", "Kit Park", 27, 108, 109);
        if (incomplete)
        {
            // Keep both final scores and the traditional box intact. Only Lake's advanced row is missing.
            var rows = games.Single(g => g.Id == "002demo002").PlayerGameAdvanced;
            rows.Remove(rows.Single(p => p.PlayerId == 30));
        }
        return (scores.ToArray(), games.ToArray());
    }

    public static object Run(string? choice = null) => Run(new DateOnly(2026, 12, 12), false, choice);

    public static object Run(DateOnly date, bool incomplete = false, string? choice = null)
    {
        var folder = Directory.CreateTempSubdirectory();
        var culture = CultureInfo.CurrentCulture;
        try
        {
            // Keep temporary filenames and sample copy independent of the host calendar.
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var desk = new EditionStore(folder.FullName, EditionSource.Fictional);
            var morning = date.ToDateTime(new TimeOnly(6, 30));
            var (scores, games) = Fixture(date, incomplete);
            var list = MorningPaper.Select(date, scores, games);
            var draft = desk.Tick(morning, list);
            if (choice != null) draft = desk.Choose(morning, draft.Version, choice);
            // Only this fictional player has a known pregame high in the demo.
            if (draft.Lead is { GameId: "002demo001", PlayerId: 10, Points: int points })
            {
                var tagline = ScoringHigh.Describe("Sam Rivers", points, previousHigh: 30, verified: true);
                draft = desk.SetTagline(morning, draft.Version, draft.Revision, tagline);
            }
            var published = desk.Tick(morning.AddMinutes(30), list);
            return new { synthetic = true, edition = date, gameDate = date.AddDays(-1), draft,
                published.Status, published.Lead, published.Tagline,
                // The same file the page reads, labeled fictional. Null while the slate is incomplete.
                paper = published.Status == "published" ? EditionStore.Public(published, EditionSource.Fictional) : null };
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            folder.Delete(true);
        }
    }
}
