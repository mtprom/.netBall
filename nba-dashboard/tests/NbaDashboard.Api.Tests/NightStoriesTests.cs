using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Api.Tests;

public class NightStoriesTests
{
    private static readonly DateOnly Night = new(2024, 1, 20);
    private static readonly Dictionary<int, Team> Clubs = new[] { "Oakton", "Elmira", "Ashford", "Bayview", "Cedar", "Dover" }
        .Select((city, i) => new Team { Id = i + 1, City = city, Name = "Club", Abbreviation = city[..3].ToUpperInvariant() }).ToDictionary(t => t.Id);

    private readonly List<Game> games = [];
    private readonly List<Game> old = [];

    // Player 101 is a starter for team 1, and 106 to 108 come off its bench. Everyone else is ordinary,
    // and the home team wins by the margin, which its second starter scores.
    private Game Play(DateOnly day, int home, int away, int margin = 2, bool past = false)
    {
        var list = past ? old : games;
        var game = new Game
        {
            Id = $"002{(past ? 22 : 23)}{list.Count + 1:D5}", Status = "Final", Date = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            HomeTeamId = home, VisitorTeamId = away, HomeTeam = Clubs[home], VisitorTeam = Clubs[away]
        };
        foreach (var team in new[] { home, away })
            for (var n = 1; n <= 8; n++)
            {
                var row = new PlayerGameStats
                {
                    GameId = game.Id, TeamId = team, PlayerId = team * 100 + n, Minutes = 30, StartPosition = n <= 5 ? "G" : "",
                    Player = new Player { FirstName = "Player", LastName = $"{team * 100 + n}" }, Rebounds = 4, Assists = 2
                };
                Shoot(row, 12 + (n == 2 && (team == home) == margin > 0 ? Math.Abs(margin) : 0));
                game.PlayerGameStats.Add(row);
            }
        list.Add(game);
        Settle(game);
        return game;
    }

    private static void Shoot(PlayerGameStats row, int points) =>
        (row.Points, row.FieldGoalsMade, row.FieldGoalsAttempted, row.ThreePointersMade, row.FreeThrowsMade) = (points, points / 2, points / 2 + 4, 0, points % 2);

    private static void Settle(Game game)
    {
        game.HomeScore = game.PlayerGameStats.Where(p => p.TeamId == game.HomeTeamId).Sum(p => p.Points);
        game.VisitorScore = game.PlayerGameStats.Where(p => p.TeamId == game.VisitorTeamId).Sum(p => p.Points);
    }

    private static PlayerLine[] Log(IEnumerable<Game> games, bool detail = true) => games.SelectMany(g => g.PlayerGameStats.Where(p => p.Minutes > 0)
        .Select(p => new PlayerLine(g.Id, DateOnly.FromDateTime(g.Date), p.TeamId, p.PlayerId, p.Points, p.Rebounds, p.Assists,
            detail ? new(p.Steals, p.Blocks, p.FieldGoalsMade, p.FieldGoalsAttempted, p.ThreePointersMade, p.FreeThrowsMade, p.PlusMinus) : null))).ToArray();

    private NightFacts Facts(PlayerLine[]? log = null) => NightFacts.From(Night, log ?? Log(games), games, Log(old, detail: false));
    private Story[] Told(PlayerLine[]? log = null, HashSet<(string, int)>? disputed = null) => NightStories.Find(
        games.Where(g => DateOnly.FromDateTime(g.Date) == Night).ToArray(), Facts(log), disputed ?? []).Select(s => s.Story).ToArray();
    private Story? One(string angle) => Told().SingleOrDefault(s => s.Angle == angle);

    // A quiet opening month, and then team 1 at home to team 2.
    private Game Tonight(int margin = 2, int earlier = 2)
    {
        for (var i = 0; i < earlier; i++) Play(Night.AddDays(-50 + i), 1 + i % 2, 2 - i % 2);
        return Play(Night, 1, 2, margin);
    }

    private static PlayerGameStats Row(Game game, int player) => game.PlayerGameStats.Single(p => p.PlayerId == player);

    private static void Line(Game game, int player, int points, int rebounds = 4, int assists = 2, int steals = 0, int blocks = 0)
    {
        var row = Row(game, player);
        Shoot(row, points);
        (row.Rebounds, row.Assists, row.Steals, row.Blocks) = (rebounds, assists, steals, blocks);
        Settle(game);
    }

    [Fact]
    public void AnOrdinaryNightHasNoStories()
    {
        Tonight();
        Assert.Empty(Told());
    }

    [Theory]
    [InlineData(17, 11, 11, 0, 0, "triple-double", "Player 101 had a triple-double with 17 points, 11 rebounds and 11 assists")]
    [InlineData(12, 10, 2, 10, 0, "triple-double", "Player 101 had a triple-double with 12 points, 10 rebounds and 10 steals")]
    [InlineData(17, 11, 9, 0, 0, "triple-double", null)]
    [InlineData(21, 9, 12, 0, 0, "one-short", "Player 101 finished one rebound short of a triple-double")]
    [InlineData(21, 12, 9, 0, 0, "one-short", "Player 101 finished one assist short of a triple-double")]
    [InlineData(21, 9, 9, 0, 0, "one-short", null)]
    [InlineData(21, 10, 12, 0, 0, "one-short", null)]
    [InlineData(19, 9, 12, 0, 0, "one-short", null)]
    [InlineData(24, 10, 9, 0, 0, "unmatched", "Nobody else has matched Player 101’s 24 points, 10 rebounds and 9 assists in a regular-season game this season")]
    [InlineData(24, 7, 9, 0, 0, "unmatched", null)]
    [InlineData(10, 20, 2, 0, 0, "glass", "Player 101 pulled down 20 rebounds")]
    [InlineData(10, 19, 2, 0, 0, "glass", null)]
    [InlineData(10, 2, 15, 0, 0, "passing", "Player 101 handed out 15 assists")]
    [InlineData(10, 2, 14, 0, 0, "passing", null)]
    [InlineData(12, 4, 2, 6, 1, "defense", "Player 101 had 6 steals and 1 block")]
    [InlineData(12, 4, 2, 5, 1, "defense", null)]
    public void OneBigLine(int points, int rebounds, int assists, int steals, int blocks, string angle, string? headline)
    {
        Line(Tonight(), 101, points, rebounds, assists, steals, blocks);
        Assert.Equal(headline, One(angle)?.Headline);
    }

    [Fact]
    public void ALineSomeoneElseReachedIsNotUnmatched()
    {
        Tonight();
        Line(games[0], 203, 24, 10, 9);
        Line(games[^1], 101, 24, 10, 9);
        Assert.Null(One("unmatched"));
        Line(games[^1], 101, 25, 10, 9);
        Assert.NotNull(One("unmatched"));
        // One stored score the log disagrees with, far from tonight, is enough to stop a claim about the league.
        var log = Log(games);
        Row(games[1], 105).Rebounds++;
        Assert.DoesNotContain(Told(log), s => s.Angle == "unmatched");
    }

    [Fact]
    public void ShootingAndRoleStories()
    {
        var game = Tonight(20);
        var (shooter, perfect, quick, quiet) = (Row(game, 101), Row(game, 103), Row(game, 106), Row(game, 107));
        (shooter.Points, shooter.ThreePointersMade, shooter.FieldGoalsMade, shooter.FieldGoalsAttempted) = (24, 8, 8, 15);
        (perfect.Points, perfect.FieldGoalsMade, perfect.FieldGoalsAttempted) = (16, 8, 8);
        Shoot(quick, 33);
        quick.Minutes = 19.9m;
        Shoot(quiet, 0);
        quiet.PlusMinus = 24;
        Settle(game);
        Assert.Equal("Player 101 made 8 threes", One("threes")!.Headline);
        Assert.Equal("Player 103 took 8 shots and made them all", One("perfect")!.Headline);
        Assert.Equal("Player 106 scored 33 in less than 20 minutes", One("quick")!.Headline);
        Assert.Equal("Player 106 came off the bench and outscored everyone with 33", One("bench")!.Headline);
        Assert.Contains("more than 32.", One("bench")!.Article!.Summary);
        Assert.Equal("Player 107 went scoreless, and Oakton won those minutes by 24", One("quiet-star")!.Headline);
        Assert.Equal(new StoryFigure("+24", "Plus-minus"), One("quiet-star")!.Figure);

        (perfect.FieldGoalsAttempted, quick.Minutes, shooter.ThreePointersMade) = (9, 20, 7);
        Shoot(Row(game, 102), 33);
        Row(game, 201).PlusMinus = 25;
        Settle(game);
        Assert.Empty(Told().Select(s => s.Angle).Intersect(["threes", "perfect", "quick", "bench", "quiet-star"]));
    }

    [Fact]
    public void OnlyTheStoryAboutPlusMinusNeedsItToMatch()
    {
        var game = Tonight(20);
        Line(game, 101, 24, 10, 9);
        Shoot(Row(game, 107), 0);
        Row(game, 107).PlusMinus = 24;
        Settle(game);
        string[] Both(PlayerLine[] log) => [.. Told(log).Select(s => s.Angle).Where(a => a is "unmatched" or "quiet-star")];
        Assert.Equal(["unmatched", "quiet-star"], Both(Log(games)));
        // One point off for somebody else that night leaves the best plus-minus in doubt, and nothing more.
        var log = Log(games);
        Row(game, 205).PlusMinus--;
        Assert.Equal(["unmatched"], Both(log));
    }

    [Theory]
    [InlineData(36, 35, "Player 201 scored 36 against Player 101’s 35")]
    [InlineData(36, 34, null)]
    public void BothTopScorersMakeADuel(int theirs, int ours, string? headline)
    {
        var game = Tonight();
        Line(game, 101, ours);
        Line(game, 201, theirs);
        Assert.Equal(headline, One("duel")?.Headline);
    }

    [Theory]
    [InlineData(20, 14, "Player 101 has scored at least 20 in 15 straight regular-season games")]
    [InlineData(20, 15, null)] // The next one to print is the twentieth.
    [InlineData(30, 4, "Player 101 has scored at least 30 in 5 straight regular-season games")]
    [InlineData(29, 4, null)]
    public void ALongRunIsToldAtSetLengths(int points, int before, string? headline)
    {
        Line(Play(Night.AddDays(-2 * before - 2), 1, 2), 101, 9);
        for (var i = before; i >= 0; i--) Line(Play(Night.AddDays(-2 * i), 1, 2), 101, points);
        Assert.Equal(headline, One("long-run")?.Headline);
    }

    [Fact]
    public void ALongRunSinceOpeningNightMayBeLongerThanTheSeason()
    {
        for (var i = 14; i >= 0; i--) Line(Play(Night.AddDays(-2 * i), 1, 2), 101, 20);
        var story = One("long-run")!;
        Assert.Equal("Player 101 has scored at least 20 in every regular-season game played this season, 15 in all", story.Headline);
        Assert.DoesNotContain("straight", story.Headline + story.Article!.Summary + story.Figure!.Label, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(28, 20, "Player 101 scored 20 in a first regular-season game in 28 days")]
    [InlineData(27, 20, null)]
    [InlineData(28, 19, null)]
    public void AReturnIsMeasuredFromTheLastAppearance(int days, int points, string? headline)
    {
        Play(Night.AddDays(-days), 1, 2);
        // The team kept playing, and he is in the box score without having entered.
        var missed = Play(Night.AddDays(-3), 1, 2);
        var row = Row(missed, 101);
        Shoot(row, 0);
        (row.Minutes, row.Rebounds, row.Assists, row.FieldGoalsAttempted) = (0, 0, 0, 0);
        Settle(missed);
        Line(Play(Night, 1, 2), 101, points);
        Assert.Equal(headline, One("return")?.Headline);
    }

    [Fact]
    public void AFirstGameAgainstAnOldTeam()
    {
        for (var i = 0; i < 41; i++)
        {
            var before = Play(new DateOnly(2022, 11, 1).AddDays(2 * i), 2, 3, past: true);
            Row(before, 203).PlayerId = 101;
        }
        Play(Night.AddDays(-40), 1, 3);
        Line(Play(Night, 1, 2), 101, 22);
        var story = One("old-team")!;
        Assert.Equal("Player 101 scored 22 in a first regular-season game against Elmira since leaving", story.Headline);
        Assert.Contains("last played a regular-season game for Elmira on January 20, 2023.", story.Article!.Summary);
        // Having met them once already, tonight is not the first.
        games.Insert(0, Play(Night.AddDays(-20), 1, 2));
        games.RemoveAt(games.Count - 1);
        Assert.Null(One("old-team"));
    }

    [Theory]
    [InlineData(7, true, "Oakton won a 7th straight regular-season game")]
    [InlineData(8, true, null)]
    [InlineData(10, true, "Oakton won a 10th straight regular-season game")]
    [InlineData(8, false, "Oakton lost an 8th straight regular-season game")]
    [InlineData(7, false, null)]
    public void TeamRuns(int games, bool won, string? headline)
    {
        Play(Night.AddDays(-games - 1), 1, 6, won ? -4 : 4);
        // A different opponent each time, so theirs is not a run as well.
        for (var i = games - 1; i >= 0; i--) Play(Night.AddDays(-i), 1, 2 + i % 5, won ? 4 : -4);
        Assert.Equal(headline, Told().SingleOrDefault(s => s.Angle is "team-run" or "team-skid" && s.TeamId == 1)?.Headline);
    }

    [Fact]
    public void ARunFromOpeningNightIsOnlyTheStartOfASeason()
    {
        // The same two teams each night, so one run is wins and the other losses, and both are told.
        for (var i = 9; i >= 0; i--) Play(Night.AddDays(-i), 1, 2, 4);
        var told = Told();
        Assert.Equal(["Oakton opened the season with 10 straight wins", "Elmira opened the season with 10 straight losses"], told.Select(s => s.Headline));
        Assert.Equal(2, told.DistinctBy(s => s.Key).Count());
        Play(Night.AddDays(1), 2, 1);
        games[^1].Date = games[^2].Date;
        games.RemoveAt(games.Count - 2);
        Assert.Equal(["Elmira won after opening the season with 9 straight losses", "Elmira beat Oakton, who had opened the season with 9 straight wins"],
            Told().Where(s => s.Angle == "snapped").Select(s => s.Headline));
    }

    [Fact]
    public void ABenchStoryNeedsBothTeamsStarters()
    {
        var game = Tonight();
        Line(game, 106, 33);
        Assert.NotNull(One("bench"));
        foreach (var row in game.PlayerGameStats.Where(p => p.TeamId == 2)) row.StartPosition = "";
        Assert.Null(One("bench"));
    }

    [Fact]
    public void RunsThatEndAreTold()
    {
        Play(Night.AddDays(-9), 1, 3);
        Play(Night.AddDays(-9), 2, 4, -4);
        for (var i = 1; i <= 6; i++) { Play(Night.AddDays(-i), 1, 3, -4); Play(Night.AddDays(-i), 2, 4, 4); }
        Play(Night, 1, 2);
        Assert.Equal(["Oakton won after 6 straight regular-season losses", "Oakton ended Elmira’s run of 6 straight regular-season wins"],
            Told().Where(s => s.Angle == "snapped").Select(s => s.Headline));
    }

    [Theory]
    [InlineData(15, "Oakton, 0–15 before the game, beat Elmira, who were 15–0")]
    [InlineData(14, null)]
    public void AnUpsetNeedsEnoughGames(int before, string? headline)
    {
        for (var i = 1; i <= before; i++) { Play(Night.AddDays(-i), 1, 3, -4); Play(Night.AddDays(-i), 2, 4, 4); }
        Play(Night, 1, 2);
        Assert.Equal(headline, One("upset")?.Headline);
    }

    [Theory]
    [InlineData(25, 15, "Oakton lost to Elmira by 25, then won the next regular-season meeting by 15")]
    [InlineData(25, 14, null)]
    [InlineData(14, 30, null)]
    public void AReversalComparesTheLastMeeting(int lost, int won, string? headline)
    {
        Play(Night.AddDays(-10), 2, 1, lost);
        Play(Night, 1, 2, won);
        Assert.Equal(headline, One("reversal")?.Headline);
    }

    [Fact]
    public void AJinxNeedsTheEarlierWinInHand()
    {
        for (var i = 0; i < 8; i++) Play(new DateOnly(2022, 12, 1).AddDays(i), 2, 1, past: true);
        Play(Night, 1, 2);
        // Eight losses on file, but nothing shows when they began.
        Assert.Null(One("jinx"));
        Play(new DateOnly(2022, 11, 30), 1, 2, past: true);
        var story = One("jinx")!;
        Assert.Equal("Oakton beat Elmira after 8 straight regular-season losses to them", story.Headline);
        Assert.Contains("was on November 30, 2022.", story.Article!.Summary);
        old.RemoveAt(0);
        Assert.Null(One("jinx"));
    }

    [Fact]
    public void LosingEarlierSeasonsCostsOnlyTheirOwnStories()
    {
        Play(new DateOnly(2022, 11, 30), 1, 2, past: true);
        for (var i = 0; i < 8; i++) Play(new DateOnly(2022, 12, 1).AddDays(i), 2, 1, past: true);
        var game = Play(Night, 1, 2);
        Line(game, 101, 17, 11, 11);
        string[] Angles(SeasonPicks picks) => picks.Facts == null ? [] : [.. NightStories.Find([game], picks.Facts, picks.Disputed).Select(s => s.Story.Angle)];
        var full = new SeasonPicks(null, []) { Facts = Facts() };
        Assert.Equal(["triple-double", "jinx"], Angles(full));
        // The lists a draft may have been made from while something was down.
        Assert.Equal([["triple-double"], [], []], full.Lesser().Select(Angles));
    }

    [Fact]
    public void AWinOnFewerBasketsSaysWhereThePointsCameFrom()
    {
        var game = Tonight();
        foreach (var n in new[] { 1, 3, 4, 5 })
        {
            var row = Row(game, 100 + n);
            (row.FieldGoalsMade, row.FreeThrowsMade) = (row.FieldGoalsMade - 2, 4);
        }
        var story = One("fewer-baskets")!;
        Assert.Equal("Oakton beat Elmira while making 7 fewer shots", story.Headline);
        Assert.Contains("The difference came from 16 more free throws.", story.Article!.Summary);
        Assert.Equal(new StoryFigure("41–48", "Shots made"), story.Figure);
    }

    [Fact]
    public void AnyDoubtWithholdsTheStory()
    {
        var game = Tonight();
        Line(game, 101, 17, 11, 11);
        Line(game, 201, 12, 4, 2, 9);
        Assert.Equal(2, Told().Length);
        var log = Log(games);
        // A correction to one rebound silences his story alone.
        Row(game, 101).Rebounds = 12;
        Assert.Equal(201, Assert.Single(Told(log)).PlayerId);
        Row(game, 101).Rebounds = 11;
        // A kept log from an earlier release has nothing to check steals against.
        Assert.Equal(101, Assert.Single(Told(Log(games, detail: false))).PlayerId);
        Assert.Empty(Told(disputed: [(game.Id, 2)]));
        // Without a name there is nobody to write about.
        Row(game, 101).Player = new();
        Assert.Equal(201, Assert.Single(Told()).PlayerId);
    }

    [Fact]
    public void AMissingGameWithholdsItsTeamsRuns()
    {
        for (var i = 6; i >= 0; i--) Play(Night.AddDays(-i), 1, 2 + i % 5, 4);
        var log = Log(games);
        Assert.Contains(Told(log), s => s.Angle == "team-run");
        games.RemoveAt(2);
        Assert.DoesNotContain(Told(log), s => s.Angle == "team-run");
    }

    [Fact]
    public void AThirdStoryOfOneKindGivesWay()
    {
        NightStory Ranked(int id, string angle, decimal score) => new(score, new($"{id}", angle, angle, "", 0, id));
        string[] Front(params NightStory[] ranked) => FrontPage.Arrange(ranked).Select(s => s.GameId).ToArray();
        Assert.Equal(["1", "2", "4", "3"], Front(Ranked(1, "season-high", 70), Ranked(2, "scoring", 68), Ranked(3, "season-high", 66), Ranked(4, "upset", 60)));
        // Variety is not worth a story much weaker than the one it would replace.
        Assert.Equal(["1", "2", "3", "4"], Front(Ranked(1, "season-high", 90), Ranked(2, "scoring", 88), Ranked(3, "season-high", 86), Ranked(4, "upset", 60)));
        Assert.Equal(["1", "2", "3"], Front(Ranked(1, "upset", 90), Ranked(2, "finish", 88), Ranked(3, "reversal", 86)));
        Assert.Equal(10, FrontPage.Arrange(Enumerable.Range(1, 12).Select(i => Ranked(i, "upset", 60)).ToArray()).Length);
    }

    [Fact]
    public void ThePaperPrintsEachPerformanceOnceWithItsOwnNumber()
    {
        var game = Tonight();
        Line(game, 101, 24, 14, 12);
        var facts = Facts();
        var score = new FinalScore(game.Id, 1, game.HomeScore, 2, game.VisitorScore);
        foreach (var row in game.PlayerGameStats) game.PlayerGameAdvanced.Add(new() { GameId = game.Id, PlayerId = row.PlayerId, TeamId = row.TeamId });
        var list = MorningPaper.Select(Night.AddDays(1), [score], [game], new SeasonPicks(null, []) { Facts = facts });
        var lead = Assert.Single(list.Stories);
        Assert.Equal(("unmatched", 101), (lead.Angle, lead.PlayerId));
        Assert.Equal(lead, list.Teams!.Single(t => t.TeamId == 1));
        // Nothing but the scoring rules runs without the facts.
        Assert.Empty(MorningPaper.Select(Night.AddDays(1), [score], [game], new SeasonPicks(null, []) { Facts = facts }.WithoutStories()).Stories);
    }

    [Fact]
    public void AKeptLogRemembersTheWholeLine()
    {
        PlayerLine[] lines = [new("1", Night, 1, 2, 30, 4, 5, new(1, 2, 10, 20, 3, 7, -4)), new("1", Night, 1, 3, 30)];
        var kept = JsonSerializer.Serialize(lines);
        Assert.Equal(lines.Select(l => l.Detail), JsonSerializer.Deserialize<PlayerLine[]>(kept)!.Select(l => l.Detail));
        // Past seasons are kept without it, so their files do not grow.
        Assert.DoesNotContain("Detail", JsonSerializer.Serialize(lines[1]));
    }
}
