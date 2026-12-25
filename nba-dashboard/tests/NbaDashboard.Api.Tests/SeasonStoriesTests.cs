using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Api.Tests;

public class SeasonStoriesTests
{
    internal static readonly DateOnly Start = new(2023, 12, 1);
    internal static readonly DateOnly Night = Start.AddDays(8);

    // Scores of each team's featured player across nine nights. Player N plays for team N.
    //   1: new high. 2: 50+ below an earlier high. 3: third straight high-scoring game. 4: slump.
    private static readonly int[][] Points =
    [
        [17, 0, 4, 5, 4, 6, 6, 39, 60], [55, 50, 50, 50, 50, 50, 50, 50, 50],
        [10, 10, 10, 10, 10, 10, 40, 41, 39], [30, 30, 30, 30, 30, 30, 30, 30, 2]
    ];

    // Each team: the featured player, seven teammates (the second never scores) and a player who
    // never entered. 
    internal static (List<PlayerLine> Log, List<Game> Games) Season(int last = 60)
    {
        var log = new List<PlayerLine>();
        var games = new List<Game>();
        for (var day = 0; day < 9; day++)
        for (var home = 1; home <= 3; home += 2)
        {
            var game = new Game
            {
                Id = $"00223{2 * day + (home + 1) / 2:D5}", Status = "Final", HomeTeamId = home, VisitorTeamId = home + 1,
                Date = Start.AddDays(day).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            };
            foreach (var team in new[] { home, home + 1 })
            {
                void Add(int player, decimal minutes, int points) => game.PlayerGameStats.Add(new()
                    { GameId = game.Id, PlayerId = player, TeamId = team, Minutes = minutes, Points = points });
                Add(team, 30, team == 1 && day == 8 ? last : Points[team - 1][day]);
                for (var n = 1; n <= 7; n++) Add(team * 100 + n, 30, n switch { 1 => 10 + team, 2 => 0, _ => 10 });
                Add(team * 100 + 8, 0, 0);
            }
            Sum(game);
            log.AddRange(game.PlayerGameStats.Where(p => p.Minutes > 0)
                .Select(p => new PlayerLine(game.Id, Start.AddDays(day), p.TeamId, p.PlayerId, p.Points)));
            games.Add(game);
        }
        return (log, games);
    }

    // What the nightly job does: the stored team score is the sum of the stored player rows.
    private static void Sum(Game game)
    {
        game.HomeScore = game.PlayerGameStats.Where(p => p.TeamId == game.HomeTeamId).Sum(p => p.Points);
        game.VisitorScore = game.PlayerGameStats.Where(p => p.TeamId == game.VisitorTeamId).Sum(p => p.Points);
    }

    private static readonly (int, SeasonAngle)[] All =
        [(1, SeasonAngle.High), (2, SeasonAngle.Volume), (3, SeasonAngle.Streak), (4, SeasonAngle.Slump)];

    private static SeasonStory[] Stories(IEnumerable<PlayerLine> log, IEnumerable<Game> games) =>
        SeasonStories.Find(Night, log, games).ToArray();
    private static (int, SeasonAngle)[] Claims(IEnumerable<PlayerLine> log, IEnumerable<Game> games) =>
        Stories(log, games).Select(c => (c.Featured.PlayerId, c.Angle)).Order().ToArray();

    [Fact]
    public void FindsHighsVolumeStreaksAndSlumps()
    {
        var (log, games) = Season();
        Assert.Equal(All, Claims(log, games));
    }

    [Theory]
    [InlineData("missing row", false)]
    [InlineData("missing game", true)]
    [InlineData("corrected points", false)]
    [InlineData("wrong team", false)]
    [InlineData("wrong date", true)]
    [InlineData("duplicate row", false)]
    [InlineData("extra game", false)]
    public void AMismatchWithholdsOnlyThePlayersItTouches(string issue, bool wholeGame)
    {
        var (log, games) = Season();
        var game = games[1]; // Teams 3 and 4, first night.
        var row = game.PlayerGameStats.Single(p => p.PlayerId == 4);
        switch (issue)
        {
            case "missing row": game.PlayerGameStats.Remove(row); break;
            case "missing game": games.Remove(game); break;
            // The team score still adds up. Only the season log shows the change.
            case "corrected points": row.Points -= 2; game.PlayerGameStats.Single(p => p.PlayerId == 402).Points += 2; break;
            case "wrong team": row.TeamId = 3; break;
            case "wrong date": game.Date = game.Date.AddDays(1); break;
            case "duplicate row": game.PlayerGameStats.Add(new() { GameId = game.Id, PlayerId = 4, TeamId = 4 }); break;
            case "extra game": log.RemoveAll(l => l.GameId == game.Id && l.PlayerId == 4); break;
        }
        Sum(game);
        Assert.Equal(All.Where(c => c.Item1 != 4 && !(wholeGame && c.Item1 == 3)), Claims(log, games));
    }

    [Fact]
    public void ANightOffIsNotAScorelessGame()
    {
        var (log, games) = Season();
        foreach (var i in new[] { 3, 5, 7 })
        {
            var star = games[i].PlayerGameStats.Single(p => p.PlayerId == 4);
            (star.Minutes, star.Points) = (0, 0);
            log.RemoveAll(l => l.GameId == games[i].Id && l.PlayerId == 4);
        }
        var slump = Stories(log, games).Single(c => c.Angle == SeasonAngle.Slump);
        Assert.Equal(30m, slump.Window.Average);
        Assert.Equal(5, slump.Window.Baseline.Count);
    }

    [Fact]
    public void AnAppearanceTooShortToShowMinutesStillCounts()
    {
        var (log, games) = Season();
        var row = games[1].PlayerGameStats.Single(p => p.PlayerId == 4);
        (row.Minutes, row.Points) = (0, 0);
        var i = log.FindIndex(l => l.GameId == games[1].Id && l.PlayerId == 4);
        log[i] = log[i] with { Points = 0 };
        var slump = Stories(log, games).Single(c => c.Angle == SeasonAngle.Slump);
        Assert.Equal(26.25m, slump.Window.Average);
    }

    [Theory]
    [InlineData(19, false)]
    [InlineData(20, true)]
    public void LeavingEarlyIsNotASlump(int minutes, bool slump)
    {
        var (log, games) = Season();
        games[^1].PlayerGameStats.Single(p => p.PlayerId == 4).Minutes = minutes;
        Assert.Equal(slump, Claims(log, games).Contains((4, SeasonAngle.Slump)));
    }

    [Theory]
    [InlineData(10, "Pat Example scored at least 39 in 3 straight games played")]
    [InlineData(40, "Pat Example scored at least 39 in 4 straight games played")]
    public void AStreakPrintsItsRealLength(int before, string headline)
    {
        var (log, games) = Season();
        // The sixth night, one before the last three.
        var game = games[11];
        game.PlayerGameStats.Single(p => p.PlayerId == 3).Points = before;
        var i = log.FindIndex(l => l.GameId == game.Id && l.PlayerId == 3);
        log[i] = log[i] with { Points = before };

        var paper = Print(Tonight(games), SeasonStories.Select(Night, log, games));
        Assert.Contains(headline, paper.Stories.Select(s => s.Headline));
    }

    [Fact]
    public void TeammatesPointsComeFromTheCorrectedBoxScoreNotTheSavedLog()
    {
        var (log, games) = Season();
        var picks = SeasonStories.Select(Night, log, games);
        var tonight = Tonight(games);
        var before = Print(tonight, picks).Stories[0];
        var game = tonight.Single(g => g.Id == before.GameId);
        game.PlayerGameStats.First(p => p.TeamId == before.TeamId && p.PlayerId != before.PlayerId).Points += 2;
        if (game.HomeTeamId == before.TeamId) game.HomeScore += 2; else game.VisitorScore += 2;
        Assert.Equal(before.Teammates + 2, Print(tonight, picks).Stories[0].Teammates);
    }

    /// <summary>The night's stored games with the names a paper prints.</summary>
    private static Game[] Tonight(IEnumerable<Game> games)
    {
        var tonight = games.Where(g => DateOnly.FromDateTime(g.Date) == Night).ToArray();
        foreach (var g in tonight)
        {
            (g.HomeTeam, g.VisitorTeam) = (new() { Abbreviation = "AAA" }, new() { Abbreviation = "BBB" });
            foreach (var p in g.PlayerGameStats)
            {
                p.Player = new() { FirstName = "Pat", LastName = "Example" };
                g.PlayerGameAdvanced.Add(new() { PlayerId = p.PlayerId, TeamId = p.TeamId });
            }
        }
        return tonight;
    }

    private static Shortlist Print(Game[] tonight, SeasonPicks picks) =>
        MorningPaper.Select(Night.AddDays(1), tonight.Select(g => new FinalScore(g.Id, g.HomeTeamId, g.HomeScore,
            g.VisitorTeamId, g.VisitorScore)).ToArray(), tonight, picks);

    [Fact]
    public void LaterGamesChangeNothing()
    {
        static string Run(int last)
        {
            var (log, games) = Season(last);
            return JsonSerializer.Serialize(SeasonStories.Select(Night.AddDays(-1), log, games));
        }
        Assert.Equal(Run(60), Run(99));
    }
}
