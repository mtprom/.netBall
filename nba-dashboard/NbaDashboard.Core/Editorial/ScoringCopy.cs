using System.Globalization;

namespace NbaDashboard.Core.Editorial;

// Caller supplies verified historical labels for this game, never current roster names.
public sealed record GameNames(string GameId, int PlayerId, string Player, int TeamId, string Team,
    int OpponentId, string Opponent);

public sealed record ScoringCopy(string StoryId, ScoringRow Featured, ScoringResult Result,
    string? ClaimKey, ScoringWindow? Comparison, uint Seed, string? PreviousTemplate,
    string Template, IReadOnlyList<string> Headlines, string Headline, string Introduction,
    string BriefHeadline, string Brief, string? Expanded)
{
    public string Version => "scoring-copy:v1";

    // For eligible regular-season breakout claims from a verified P2 replay.
    public static ScoringCopy? Breakout(string storyId, ScoringBreakout window, ScoringResult game, string claimKey, GameNames names,
        uint seed, string? previousTemplate, IReadOnlyCollection<string> withdrawnGames)
    {
        var row = window.Featured;
        if (row.GameId != names.GameId || row.PlayerId != names.PlayerId || row.TeamId != names.TeamId ||
            game.GameId != row.GameId || game.Date != row.Date || game.TeamId != row.TeamId ||
            game.OpponentId != names.OpponentId || game.TeamId == game.OpponentId ||
            game.Points == game.OpponentPoints || game.OpponentPoints < 0 ||
            row.Points is not int points || points < 0 || points > game.Points ||
            withdrawnGames.Contains(row.GameId) || names.Team == names.Opponent ||
            new[] { names.Player, names.Team, names.Opponent }.Any(s =>
                string.IsNullOrWhiteSpace(s) || s.Trim() != s || s.Any(char.IsControl)))
            return null;

        var player = names.Player;
        var team = names.Team;
        var opponent = names.Opponent;
        var score = $"{Math.Max(game.Points, game.OpponentPoints)}–{Math.Min(game.Points, game.OpponentPoints)}";
        var final = game.Won ? $"{team} beat {opponent} {score}" : $"{team} lost to {opponent} {score}";
        var outcome = $"{final}.";
        var date = game.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
        var datedOutcome = $"{final} in the game on {date}.";
        var result = game.Won ? $"win over {opponent}" : $"loss to {opponent}";
        var briefTitle = $"{points} for {player}";
        var performance = $"{player} scores {points} in {team}’s {result}";
        var scoreboard = game.Won ? $"{team} beats {opponent} behind {points} from {player}"
            : $"{opponent} beats {team} despite {points} from {player}";

        static string Points(int n) => n == 1 ? "1 point" : $"{n} points";
        if (window.Baseline.Concat(window.DidNotPlay).Any(r => withdrawnGames.Contains(r.GameId)))
        {
            var simple = $"{player} scored {points} points for {team}. {outcome}";
            return new(storyId, row, game, null, null, seed, previousTemplate, "result",
                [performance, scoreboard], performance, simple, briefTitle, simple, null);
        }

        var count = window.Baseline.Count;
        var high = window.PriorHigh;
        var scope = $"{count} regular-season appearances";
        var comparison = $"{player} scored {points} points for {team} after scoring no more than {Points(high)} in any of the previous {scope}.";
        (string Id, string Title, string Intro)[] variants =
        [
            ("player", performance, $"{comparison} {datedOutcome}"),
            ("comparison", $"{player} scores {points}, up from a high of {high} in the previous {scope}",
                $"In the previous {scope}, {player} never scored more than {Points(high)}. Against {opponent}, {player} scored {points} for {team}. {datedOutcome}"),
            ("score", scoreboard,
                $"{Points(high)} was the most {player} had scored in the previous {scope}. {player} finished with {points} for {team} against {opponent}. {datedOutcome}")
        ];
        var index = (int)(seed % variants.Length);
        if (variants[index].Id == previousTemplate) index = (index + 1) % variants.Length;
        var (template, headline, intro) = variants[index];
        var average = window.PregameAverage.ToString("0.#", CultureInfo.InvariantCulture);
        var rest = game.Points - points;
        var expanded = $"{player} averaged {average} {(average == "1" ? "point" : "points")} per game across those {count} appearances. " +
            $"The rest of the team combined for {Points(rest)} against {opponent}.";
        return new(storyId, row, game, claimKey, window, seed, previousTemplate, template,
            Array.AsReadOnly(variants.Select(v => v.Title).ToArray()), headline, intro, briefTitle,
            $"{outcome} In the previous {scope}, {player} topped out at {Points(high)}.", expanded);
    }
}
