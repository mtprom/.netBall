using NbaDashboard.Core.Entities;

namespace NbaDashboard.Core.Editorial;

// One story for every team that played, for a reader who follows that team. The paper's own rules
// choose it when the team has a qualifying story. Otherwise it is a plain report of the game.
// Only for a slate that passed every check, so a team missing from the list did not play.
internal static class TeamStories
{
    // Candidates come best first.
    public static Story[] From(IReadOnlyList<Game> games, IReadOnlyList<Story> candidates, SeasonPicks? season)
    {
        return games.OrderBy(g => g.Id, StringComparer.Ordinal)
            .SelectMany(g => new[] { Best(g, g.VisitorTeamId), Best(g, g.HomeTeamId) }).ToArray();

        Story Best(Game game, int team)
        {
            var own = candidates.Where(c => c.TeamId == team).ToList();
            if (season != null) own = MorningPaper.AddSeason(own, season.For(team), games);
            return own.FirstOrDefault() ?? Report(game, team, season?.Disputed);
        }
    }

    // The team's leading scorer and the result. A shared lead, a player without a stored name, or points
    // the season log disputes leave the result alone to carry the headline.
    private static Story Report(Game game, int id, IReadOnlySet<(string GameId, int TeamId)>? doubts)
    {
        var disputed = doubts?.Contains((game.Id, id)) == true;
        var (team, other) = id == game.HomeTeamId ? (game.HomeTeam, game.VisitorTeam) : (game.VisitorTeam, game.HomeTeam);
        var (own, theirs) = (StoryArticle.Points(game, id), StoryArticle.Points(game, id == game.HomeTeamId ? game.VisitorTeamId : game.HomeTeamId));
        var (label, opponent, won) = (StoryArticle.Label(team, other), StoryArticle.Label(other, team), own > theirs);
        var rows = game.PlayerGameStats.Where(p => p.TeamId == id).ToArray();
        var top = rows.Where(p => p.Points == rows.Max(r => r.Points)).ToArray();
        if (!disputed && top.Length == 1 && StoryArticle.Name(top[0]) is { Length: > 0 } name)
            return new(game.Id, "report", $"{name} led {label} with {top[0].Points} in a {(won ? "win over" : "loss to")} {opponent}",
                MorningPaper.Line(game), 0, top[0].PlayerId, top[0].Points, own - top[0].Points, id, name,
                Article: StoryArticle.FromBox(game, top[0], doubts));
        return new(game.Id, "report", $"{label} {(won ? "beat" : "lost to")} {opponent}", MorningPaper.Line(game), 0,
            TeamId: id, Article: StoryArticle.FromBox(game, null, doubts) with { Place = team.City });
    }
}
