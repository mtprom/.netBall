using System.Globalization;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

public record FinalScore(string Id, int HomeId, int Home, int AwayId, int Away);
// Scores are every appearance this season, oldest first and ending with this game.
public record Story(string GameId, string Angle, string Headline, string Result, int Priority,
    int? PlayerId = null, int? Points = null, int? Teammates = null,
    int? TeamId = null, string? Player = null, int[]? Scores = null);
public record Shortlist(DateOnly Edition, string? Blocker, Story[] Stories);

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
        ScoringSelection? season = null)
    {
        Shortlist Wait(string reason) => new(edition, reason, []);
        if (slate.Count == 0) return Wait("No confirmed slate. Check schedule or day off.");
        if (slate.DistinctBy(s => s.Id).Count() != slate.Count ||
            !slate.Select(s => s.Id).Order().SequenceEqual(games.Select(g => g.Id).Order()))
            return Wait("Schedule and stored game IDs differ. Check yesterday's sync.");

        var candidates = new List<Story>();
        foreach (var score in slate)
        {
            var g = games.Single(x => x.Id == score.Id);
            if (!IsConfirmedFinal(edition.AddDays(-1), score, g))
                return Wait($"Check final score, teams or regular-season date for {g.Id}.");

            var rows = g.PlayerGameStats;
            if (rows.Select(p => p.PlayerId).Distinct().Count() != rows.Count ||
                !rows.Select(p => (p.TeamId, p.PlayerId)).Order()
                    .SequenceEqual(g.PlayerGameAdvanced.Select(p => (p.TeamId, p.PlayerId)).Order()) ||
                rows.Any(p => p.Points < 0 || (p.TeamId != score.HomeId && p.TeamId != score.AwayId)) ||
                !Matches(score.HomeId, score.Home) || !Matches(score.AwayId, score.Away))
                return Wait($"Check player coverage and points for {g.Id}.");

            bool Matches(int team, int total) =>
                rows.Count(p => p.TeamId == team && p.Minutes > 0) >= 5 &&
                rows.Where(p => p.TeamId == team).Sum(p => p.Points) == total;

            var result = $"{g.VisitorTeam.Abbreviation} {score.Away} · {g.HomeTeam.Abbreviation} {score.Home}";
            foreach (var p in rows.Where(p => p.Points >= 30 && p.Minutes > 0))
            {
                var name = $"{p.Player.FirstName} {p.Player.LastName}".Trim();
                if (name.Length == 0) continue;
                var others = (p.TeamId == score.HomeId ? score.Home : score.Away) - p.Points;
                if (p.Points > others)
                    candidates.Add(new(g.Id, "share", $"{name} outscored his teammates {p.Points}–{others}",
                        result, 200 + p.Points - others, p.PlayerId, p.Points, others, p.TeamId, name));
                else if (p.Points >= 50)
                    candidates.Add(new(g.Id, "scoring", $"{name} scored {p.Points}", result,
                        100 + p.Points, p.PlayerId, p.Points, others, p.TeamId, name));
            }
            if (Math.Abs(score.Home - score.Away) == 1)
            {
                var winner = score.Home > score.Away ? g.HomeTeam : g.VisitorTeam;
                candidates.Add(new(g.Id, "finish", $"{winner.Abbreviation} won by a single point", result, 100, TeamId: score.Home > score.Away ? score.HomeId : score.AwayId));
            }
        }

        var picks = new List<Story>();
        foreach (var story in candidates.OrderByDescending(c => c.Priority)
                     .ThenBy(c => c.GameId, StringComparer.Ordinal).ThenBy(c => c.PlayerId))
            if (!picks.Any(p => p.GameId == story.GameId || p.Angle == story.Angle))
                picks.Add(story);
        if (season != null) picks = AddSeason(picks, season, games);
        return picks.Count == 0 ? Wait("Complete slate, no qualifying story.") : new(edition, null, picks.Take(3).ToArray());
    }

    // On a morning with no other lead, the best ranked story leads from this score. Set it to
    // ScoringSelection.LeadThreshold (75) to leave those mornings without a paper.
    private const decimal QuietLead = 50m;

    // A ranked story strong enough to lead goes first, then the single-game rules' first pick,
    // then the best quieter story. Ranked briefs follow, and single-game picks fill what is left.
    private static List<Story> AddSeason(List<Story> picks, ScoringSelection season, IReadOnlyList<Game> games)
    {
        var briefs = season.Briefs.Select(s => Describe(s, games)).OfType<Story>().ToArray();
        var lead = season.Lead is { } top ? Describe(top, games) : picks.FirstOrDefault()
            ?? (season.Briefs.FirstOrDefault() is { } best && best.Score.Total >= QuietLead ? Describe(best, games) : null);
        if (lead is null) return picks;
        var merged = new List<Story> { lead };
        foreach (var story in briefs)
            if (!merged.Any(m => m.GameId == story.GameId && m.PlayerId == story.PlayerId))
                merged.Add(story);
        foreach (var story in picks)
            if (!merged.Any(m => m.GameId == story.GameId))
                merged.Add(story);
        return merged;
    }

    private static Story? Describe(RankedScoringStory ranked, IReadOnlyList<Game> games)
    {
        if (ranked.Evidence is not SeasonClaim claim) return null;
        var game = games.Single(g => g.Id == claim.Featured.GameId);
        var player = game.PlayerGameStats.Single(p => p.PlayerId == claim.Featured.PlayerId).Player;
        var name = $"{player.FirstName} {player.LastName}".Trim();
        if (name.Length == 0) return null;
        var points = claim.Featured.Points!.Value;
        var window = claim.Window;
        // A run is found on its last three games but may be longer. Print its real length.
        var floor = claim.Run?.Recent.Min(r => r.Points);
        var (angle, headline) = claim.Angle switch
        {
            SeasonAngle.High => ("season-high", $"{name} scored {points}, topping a personal season high of {window.PriorHigh}"),
            SeasonAngle.Volume => ("scoring", $"{name} scored {points}"),
            SeasonAngle.Slump => ("slump", string.Create(CultureInfo.InvariantCulture,
                $"{name} scored {points} after averaging {window.PregameAverage:0.0} over {window.Baseline.Count} games")),
            SeasonAngle.Streak => ("streak",
                $"{name} scored at least {floor} in {window.Baseline.Append(window.Featured).Reverse().TakeWhile(r => r.Points >= floor).Count()} straight games played"),
            _ => throw new ArgumentOutOfRangeException(nameof(ranked))
        };
        var result = $"{game.VisitorTeam.Abbreviation} {Total(game, game.VisitorTeamId)} · {game.HomeTeam.Abbreviation} {Total(game, game.HomeTeamId)}";
        return new(game.Id, angle, headline, result, (int)ranked.Score.Total, claim.Featured.PlayerId, points,
            Total(game, claim.Featured.TeamId) - points, claim.Featured.TeamId, name,
            claim.Angle == SeasonAngle.Volume ? null : window.Baseline.Append(window.Featured).Select(r => r.Points!.Value).ToArray());
    }

    private static int Total(Game game, int team) =>
        game.PlayerGameStats.Where(p => p.TeamId == team).Sum(p => p.Points);
}
