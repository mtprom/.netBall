using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

public record FinalScore(string Id, int HomeId, int Home, int AwayId, int Away);
public record Story(string GameId, string Angle, string Headline, string Result, int Priority,
    int? PlayerId = null, int? Points = null, int? Teammates = null);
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

    public static Shortlist Select(DateOnly edition, IReadOnlyList<FinalScore> slate, IReadOnlyList<Game> games)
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
                        result, 200 + p.Points - others, p.PlayerId, p.Points, others));
                else if (p.Points >= 50)
                    candidates.Add(new(g.Id, "scoring", $"{name} scored {p.Points}", result,
                        100 + p.Points, p.PlayerId, p.Points, others));
            }
            if (Math.Abs(score.Home - score.Away) == 1)
            {
                var winner = score.Home > score.Away ? g.HomeTeam : g.VisitorTeam;
                candidates.Add(new(g.Id, "finish", $"{winner.Abbreviation} won by a single point", result, 100));
            }
        }

        var picks = new List<Story>();
        foreach (var story in candidates.OrderByDescending(c => c.Priority)
                     .ThenBy(c => c.GameId, StringComparer.Ordinal).ThenBy(c => c.PlayerId))
            if (!picks.Any(p => p.GameId == story.GameId || p.Angle == story.Angle))
                picks.Add(story);
        return picks.Count == 0 ? Wait("Complete slate, no qualifying story.") : new(edition, null, picks.Take(3).ToArray());
    }
}
