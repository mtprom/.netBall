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
    public string Version => "scoring-copy:v3";

    public ScoringRun? Run { get; init; }

    // The replay supplies one verified claim, including its exact comparison samples.
    public static ScoringCopy? Draft(string storyId, IScoringClaim claim, GameNames names,
        uint seed, string? previousTemplate, IReadOnlyCollection<string> withdrawnGames)
    {
        var window = claim.Window;
        var game = claim.Context.Result;
        var row = window.Featured;
        if (row.GameId != names.GameId || row.PlayerId != names.PlayerId || row.TeamId != names.TeamId ||
            game.GameId != row.GameId || game.Date != row.Date || game.TeamId != row.TeamId ||
            game.OpponentId != names.OpponentId || game.TeamId == game.OpponentId ||
            game.Points == game.OpponentPoints || game.OpponentPoints < 0 ||
            row.Points is not int points || points < 0 || points > game.Points ||
            withdrawnGames.Contains(row.GameId) || string.Equals(names.Team, names.Opponent, StringComparison.OrdinalIgnoreCase) ||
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
        var datedOutcome = $"{final} in the regular-season game on {date}.";
        var result = game.Won ? $"win over {opponent}" : $"loss to {opponent}";
        var briefTitle = $"{player} scores {points}";
        var performance = $"{player} scores {points} in {team}’s {result}";
        var scoreboard = window.QualifiesForDrop ? $"{final}, {player} finishes with {Points(points)}"
            : game.Won ? $"{team} beats {opponent} behind {points} from {player}"
            : $"{opponent} beats {team} despite {points} from {player}";

        static string Points(int n) => n == 1 ? "1 point" : $"{n} points";
        if (window.Baseline.Concat(window.DidNotPlay).Any(r => withdrawnGames.Contains(r.GameId)))
        {
            var resultFirst = seed % 3 == 2;
            if (previousTemplate == "result-score") resultFirst = false;
            if (previousTemplate == "result-player") resultFirst = true;
            var simple = $"{player} scored {Points(points)} for {team}. {outcome}";
            return new(storyId, row, game, null, null, seed, previousTemplate,
                resultFirst ? "result-score" : "result-player",
                [performance, scoreboard], resultFirst ? scoreboard : performance, simple,
                resultFirst ? scoreboard : briefTitle, simple, null);
        }

        var count = window.Baseline.Count;
        var high = window.PriorHigh;
        var scope = $"{count} regular-season appearances";
        var rest = $"The rest of the team combined for {Points(game.Points - points)} against {opponent}.";
        var line = $"Against {opponent}, {player} scored {Points(points)} for {team}";
        string title, support, expanded;
        if (claim.Run is { } run)
        {
            var recent = run.Recent.Count;
            var earlier = run.Earlier.Count;
            var floor = run.Recent.Min(r => r.Points!.Value);
            title = $"{player} scores at least {floor} in each of the last {recent} regular-season appearances";
            support = $"{player} averaged {Average(run.RecentAverage)} over the last {recent} regular-season appearances, up from {Average(run.EarlierAverage)} over the preceding {earlier}.";
            expanded = $"{player} scored at least {Points(floor)} in each of those {recent} appearances. {rest}";
        }
        else if (window.QualifiesForDrop)
        {
            title = $"{player} finishes with {Points(points)} after averaging {Average(window.PregameAverage)} over the previous {scope}";
            support = $"{player} averaged {Average(window.PregameAverage)} per game over the previous {scope}.";
            expanded = $"The median for those {count} appearances was {Average(window.PregameMedian)}. {rest}";
        }
        else
        {
            title = points > high ? $"{player} scores {points}, up from a high of {high} in the previous {scope}"
                : points == high ? $"{player} matches a high of {high} from the previous {scope}"
                : $"{points} for {player} against {opponent}, {high - points} shy of the high from the previous {scope}";
            support = $"In the previous {scope}, {player} topped out at {Points(high)}.";
            expanded = $"{player} averaged {Average(window.PregameAverage)} per game across those {count} appearances. {rest}";
        }

        (string Id, string Title, string Intro)[] variants =
        [
            ("player", performance, $"{line}. {support} {datedOutcome}"),
            ("comparison", title, $"{support} Against {opponent}, {player} finished with {Points(points)} for {team}. {datedOutcome}"),
            ("score", scoreboard, $"In the game against {opponent}, {player} scored {points} of {team}’s {game.Points} points. {support} {datedOutcome}")
        ];
        var index = (int)(seed % variants.Length);
        if (variants[index].Id == previousTemplate) index = (index + 1) % variants.Length;
        var (template, headline, intro) = variants[index];
        var brief = $"{outcome} {support}";
        if (template == "comparison")
        {
            briefTitle = $"{Points(points)} for {player}";
            brief = $"{support} {outcome}";
        }
        else if (template == "score")
            briefTitle = scoreboard;

        return new(storyId, row, game, claim.ClaimKey, window, seed, previousTemplate, template,
            Array.AsReadOnly(variants.Select(v => v.Title).ToArray()), headline, intro, briefTitle,
            brief, expanded) { Run = claim.Run };
    }

    private static string Average(decimal value)
    {
        var number = value.ToString("0.#", CultureInfo.InvariantCulture);
        return number == "1" ? "1 point" : $"{number} points";
    }
}
