using System.Globalization;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

public record FinalScore(string Id, int HomeId, int Home, int AwayId, int Away);
// Scores are every appearance this season, oldest first and ending with this game.
// LastTime is an extra sentence, not part of the claim an editor chose.
// Figure is the number on the poster when it is not the player's points.
public record Story(string GameId, string Angle, string Headline, string Result, int Priority,
    int? PlayerId = null, int? Points = null, int? Teammates = null,
    int? TeamId = null, string? Player = null, int[]? Scores = null, StoryArticle? Article = null,
    string? LastTime = null, StoryFigure? Figure = null)
{
    // One performance can change angle as season evidence arrives.
    [System.Text.Json.Serialization.JsonIgnore]
    public string Key => FormattableString.Invariant($"{GameId}-{PlayerId?.ToString(CultureInfo.InvariantCulture) ?? Angle}");
}
// Blocker is for the editor. Reason is what a reader may see when the edition runs without stories.
// Teams has one story for each team that played, or null when the slate wasn't fully checked.
// OnThisDay comes from an earlier year, so it can run with any edition and nobody has to choose it.
public record Shortlist(DateOnly Edition, string? Blocker, Story[] Stories,
    string Schedule = EditionSchedule.Played, string? Reason = null, string[]? Finals = null, string? Note = null,
    Story? OnThisDay = null, Story[]? Teams = null)
{
    // Only for a date that the scoreboard, the league schedule and stored games all show as empty.
    public static Shortlist Quiet(DateOnly edition) => new(edition, null, [], EditionSchedule.ConfirmedEmpty);
    public static Shortlist Unconfirmed(DateOnly edition) =>
        new(edition, "No confirmed slate. Check schedule or day off.", [], EditionSchedule.Unconfirmed);
}

public static class MorningPaper
{
    // Game.Date is the provider's game date stored at UTC midnight, not a tipoff.
    public static bool IsConfirmedFinal(DateOnly providerDate, FinalScore score, Game g) =>
        g.Id.StartsWith("002", StringComparison.Ordinal) && !g.Postseason &&
        DateOnly.FromDateTime(g.Date) == providerDate && g.Status == "Final" &&
        g.HomeTeamId != g.VisitorTeamId && g.HomeScore > 0 && g.VisitorScore > 0 &&
        g.HomeScore != g.VisitorScore && !string.IsNullOrWhiteSpace(g.HomeTeam.Abbreviation) &&
        !string.IsNullOrWhiteSpace(g.VisitorTeam.Abbreviation) &&
        score == new FinalScore(g.Id, g.HomeTeamId, g.HomeScore, g.VisitorTeamId, g.VisitorScore);

    public static Shortlist Select(DateOnly edition, IReadOnlyList<FinalScore> slate, IReadOnlyList<Game> games,
        SeasonPicks? season = null)
    {
        if (slate.Count == 0) return Shortlist.Unconfirmed(edition);
        var stored = games.ToLookup(g => g.Id);
        var checks = slate.Select(s => (Score: s, Game: stored[s.Id].FirstOrDefault())).Select(x => (x.Score, x.Game,
            Problem: x.Game == null ? "missing" : Problem(edition, x.Score, x.Game))).ToArray();
        var finals = Finals(edition, slate, games);
        var open = checks.Count(x => x.Problem != null);
        Shortlist Wait(string blocker) => new(edition, blocker, [], Finals: finals, Reason:
            slate.Any(s => !s.Id.StartsWith("002", StringComparison.Ordinal))
                ? "Some of these games were outside the regular season, which this paper doesn’t cover yet."
            : (open == 0 ? "The list of games" : slate.Count == 1 ? "The night’s only box score"
                : open == 1 ? $"One of {slate.Count} box scores" : $"{open} of {slate.Count} box scores") +
                " didn’t pass our checks by the morning cutoff, " + Carries(finals));
        if (slate.DistinctBy(s => s.Id).Count() != slate.Count ||
            !slate.Select(s => s.Id).Order().SequenceEqual(games.Select(g => g.Id).Order()))
            return Wait("Schedule and stored game IDs differ. Check yesterday's sync.");
        if (checks.FirstOrDefault(x => x.Problem != null).Problem is { } problem) return Wait(problem);

        var candidates = new List<Story>();
        foreach (var (score, game, _) in checks)
        {
            var g = game!;
            var result = Line(g);
            foreach (var p in g.PlayerGameStats.Where(p => p.Points >= 30 && p.Minutes > 0))
            {
                var name = StoryArticle.Name(p);
                if (name.Length == 0 || season?.Disputed.Contains((g.Id, p.TeamId)) == true) continue;
                var others = (p.TeamId == score.HomeId ? score.Home : score.Away) - p.Points;
                if (p.Points > others)
                    candidates.Add(new(g.Id, "share", $"{name} outscored his teammates {p.Points}–{others}",
                        result, 200 + p.Points - others, p.PlayerId, p.Points, others, p.TeamId, name,
                        Article: StoryArticle.FromBox(g, p, season?.Disputed)));
                else if (p.Points >= 50)
                    candidates.Add(new(g.Id, "scoring", $"{name} scored {p.Points}", result,
                        100 + p.Points, p.PlayerId, p.Points, others, p.TeamId, name, Article: StoryArticle.FromBox(g, p, season?.Disputed)));
            }
            if (Math.Abs(score.Home - score.Away) == 1)
            {
                var (id, winner) = score.Home > score.Away ? (score.HomeId, g.HomeTeam) : (score.AwayId, g.VisitorTeam);
                candidates.Add(new(g.Id, "finish", $"{winner.Abbreviation} won by a single point", result, 100,
                    TeamId: id, Article: StoryArticle.FromBox(g, null, season?.Disputed)));
            }
        }

        var ordered = candidates.OrderByDescending(c => c.Priority)
            .ThenBy(c => c.GameId, StringComparer.Ordinal).ThenBy(c => c.PlayerId).ToArray();
        var ranked = Rank(ordered, season, games);
        var picks = FrontPage.Arrange(ranked);
        var teams = TeamStories.From(games, [.. ranked.Select(r => r.Story)], season);
        // Nothing wrong with the slate, so a reader sees a complete edition without a lead.
        return picks.Length == 0 ? new(edition, "Complete slate, no qualifying story.", [], Finals: finals, Teams: teams)
            : new(edition, null, picks, Finals: finals, Teams: teams);
    }

    // One big game from an earlier year. The caller has checked it against that season's log.
    public static Story OnThisDay(Game game, PlayerGameStats player)
    {
        var name = StoryArticle.Name(player);
        return new(game.Id, "on-this-day", string.Create(CultureInfo.InvariantCulture, $"{name} scored {player.Points} on this day in {game.Date.Year}"),
            Line(game), 0, player.PlayerId, player.Points, StoryArticle.Points(game, player.TeamId) - player.Points, player.TeamId, name,
            Article: StoryArticle.FromBox(game, player) with { SeasonChecked = true });
    }

    // Nothing was played, but games had been scheduled, so this is not a quiet day.
    // A game stored for the date contradicts that, so then the edition claims nothing about results.
    public static Shortlist AllCalledOff(DateOnly edition, bool anyStored) => anyStored
        ? new(edition, "Every game was called off, but games are stored. Check yesterday's sync.", [], Finals: [],
            Reason: "The list of games didn’t pass our checks by the morning cutoff, " + Carries([]))
        : new(edition, "Every game was called off.", [], Finals: [], Reason: NoResults);
    public const string NoResults = "Every game on the schedule was called off, so there are no results.";

    // Stored facts no longer match a draft, and there is no scoreboard to settle it.
    public static Shortlist Changed(DateOnly edition, string[] finals) => new(edition, "Stored results changed after the draft was saved.", [],
        Finals: finals, Reason: "Some stored results changed after we first checked them, " + Carries(finals));

    // The scoreboard listed more games than it marked final by the last call.
    public static Shortlist WithoutEveryFinal(DateOnly edition, int listed, IReadOnlyList<FinalScore> slate, IReadOnlyList<Game> games)
    {
        var (open, finals) = (listed - slate.Count, Finals(edition, slate, games));
        return new(edition, "A game is not final. Check the scoreboard.", [], Finals: finals, Reason:
            (listed == 1 ? "The night’s only game" : open == 1 ? $"One of {listed} games" : $"{open} of {listed} games") +
            " had no final score by the morning cutoff, " + Carries(finals));
    }

    // A final is printed when the scoreboard and the stored game agree on it.
    private static string[] Finals(DateOnly edition, IReadOnlyList<FinalScore> slate, IReadOnlyList<Game> games) =>
        slate.Select(s => games.FirstOrDefault(g => g.Id == s.Id && IsConfirmedFinal(edition.AddDays(-1), s, g)))
            .OfType<Game>().Select(Line).ToArray();

    private static string Carries(string[] finals) => finals.Length > 0
        ? "so this edition carries verified finals only." : "so this edition has no verified finals.";

    internal static string Line(Game g) =>
        $"{g.VisitorTeam.Abbreviation} {g.VisitorScore} · {g.HomeTeam.Abbreviation} {g.HomeScore}";

    // Null when the box score covers both teams and adds up to the scoreboard.
    private static string? Problem(DateOnly edition, FinalScore score, Game g)
    {
        if (!IsConfirmedFinal(edition.AddDays(-1), score, g))
            return $"Check final score, teams or regular-season date for {g.Id}.";
        var rows = g.PlayerGameStats;
        return rows.Select(p => p.PlayerId).Distinct().Count() == rows.Count &&
            rows.Select(p => (p.TeamId, p.PlayerId)).Order()
                .SequenceEqual(g.PlayerGameAdvanced.Select(p => (p.TeamId, p.PlayerId)).Order()) &&
            rows.All(p => p.Points >= 0 && (p.TeamId == score.HomeId || p.TeamId == score.AwayId)) &&
            Matches(score.HomeId, score.Home) && Matches(score.AwayId, score.Away)
            ? null : $"Check player coverage and points for {g.Id}.";

        bool Matches(int team, int total) =>
            rows.Count(p => p.TeamId == team && p.Minutes > 0) >= 5 &&
            rows.Where(p => p.TeamId == team).Sum(p => p.Points) == total;
    }


    // Every story of the night on one scale, best first, and only the best telling of each performance.
    // A 50-point game, or one that beat the rest of the team, sits just under the score that always leads.
    private static List<NightStory> Rank(IReadOnlyList<Story> singles, SeasonPicks? season, IReadOnlyList<Game> games)
    {
        var all = singles.Select(s => new NightStory(s.Angle == "finish" ? 60m : 74.9m, s)).ToList();
        if (season != null)
        {
            // The scoring comparison wins a tie with another telling of the same night.
            var told = season.Ranked.Select((s, i) => (s.Score, Story: Describe(s, games, season.Disputed, i)))
                .Where(s => s.Story != null).Select(s => new NightStory(s.Score, s.Story!));
            all.InsertRange(0, told);
            if (season.Facts is { } facts) all.AddRange(Wider(games, facts, season.Disputed));
        }
        return all.OrderByDescending(s => s.Score).DistinctBy(s => s.Story.Key).ToList();
    }

    // An extra search. If it breaks, the scoring stories still make a paper.
    private static NightStory[] Wider(IReadOnlyList<Game> games, NightFacts facts, IReadOnlySet<(string GameId, int TeamId)> disputed)
    {
        try { return [.. NightStories.Find(games, facts, disputed).Where(s => s.Score >= SeasonPicks.PrintScore)]; }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Wider story search skipped ({ex.GetType().Name}).");
            return [];
        }
    }

    private static Story? Describe(SeasonStory season, IReadOnlyList<Game> games,
        IReadOnlySet<(string GameId, int TeamId)> disputed, int position = 0)
    {
        var (window, featured) = (season.Window, season.Featured);
        var game = games.Single(g => g.Id == featured.GameId);
        var player = game.PlayerGameStats.Single(p => p.PlayerId == featured.PlayerId);
        var name = StoryArticle.Name(player);
        if (name.Length == 0) return null;
        var scores = window.Baseline.Append(featured).Select(g => g.Points).ToArray();
        var (angle, headline) = season.Angle switch
        {
            SeasonAngle.Career => ("career-high", ScoringHigh.Leap(featured.Points, window.PriorHigh) is { } leap
                ? $"{name} {leap} his regular-season career high, from {window.PriorHigh} to {featured.Points}"
                : $"{name} scored {featured.Points}, a regular-season career high"),
            SeasonAngle.High => ("season-high", $"{name} scored {featured.Points}, topping a personal season high of {window.PriorHigh}"),
            SeasonAngle.Volume => ("scoring", $"{name} scored {featured.Points}"),
            SeasonAngle.Slump => ("slump", string.Create(CultureInfo.InvariantCulture,
                $"{name} scored {featured.Points} after averaging {window.Average:0.0} over {window.Baseline.Count} games")),
            // A run is found on its last three games but may be longer. Print its real length.
            SeasonAngle.Streak => ("streak", $"{name} scored at least {season.Run!.Floor} in " +
                $"{scores.Reverse().TakeWhile(p => p >= season.Run.Floor).Count()} straight games played"),
            _ => throw new ArgumentOutOfRangeException(nameof(season))
        };
        return new(game.Id, angle, headline, Line(game), (int)season.Score, featured.PlayerId, featured.Points,
            StoryArticle.Points(game, featured.TeamId) - featured.Points, featured.TeamId, name,
            season.Angle == SeasonAngle.Volume ? null : scores, StoryArticle.FromSeason(game, player, season, position, disputed));
    }
}
