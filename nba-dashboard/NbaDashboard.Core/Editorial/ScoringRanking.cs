namespace NbaDashboard.Core.Editorial;

public sealed record ScoringResult(string GameId, DateOnly Date, int TeamId, int Points,
    int OpponentId, int OpponentPoints, string SourceRow)
{
    public bool Won => Points > OpponentPoints;
}

public sealed record ScoringContext(ScoringResult Result, IReadOnlyList<ScoringResult> OpponentHistory);

public sealed record ScoringScore(decimal Rarity, decimal Departure, decimal Magnitude,
    decimal Significance, decimal HistoricalContext, decimal Narrative)
{
    public decimal Total => .25m * Rarity + .25m * Departure + .15m * Magnitude +
        .15m * Significance + .10m * HistoricalContext + .10m * Narrative;
}

public sealed record RankedScoringStory(string Version, ScoringStory<IScoringClaim> Story,
    IScoringClaim Evidence, ScoringScore Score);

public static class ScoringRanking
{
    // Accept verified discovery output. Group before scoring so each performance has one vote.
    public static IReadOnlyList<RankedScoringStory> Rank(IEnumerable<IScoringClaim> claims) =>
        ScoringStories.Group(claims).Select(Score)
            .OrderByDescending(r => r.Score.Total)
            .ThenByDescending(r => r.Evidence.Window.Baseline.Count)
            .ThenBy(r => r.Story.StoryId, StringComparer.Ordinal)
            .ToArray();

    private static RankedScoringStory Score(ScoringStory<IScoringClaim> story)
    {
        // Compare the run and single game on the widest evidence. Keep only the
        // stronger score, breaking ties by the group's stable claim order.
        var widest = story.Claims.Max(c => c.Window.Baseline.Count);
        return story.Claims.Where(c => c.Window.Baseline.Count == widest)
            .Select(c => ScoreClaim(story, c)).MaxBy(candidate => candidate.Score.Total)!;
    }

    private static RankedScoringStory ScoreClaim(ScoringStory<IScoringClaim> story, IScoringClaim evidence)
    {
        var window = evidence.Window;
        var points = window.Featured.Points!.Value;
        var game = evidence.Context.Result;
        var history = evidence.Context.OpponentHistory;

        // Final margin up to 20 points, a win bonus and at most +/-5 for opponent record.
        var strength = history.Count == 0 ? 0m : 10m * history.Count(g => g.Won) / history.Count - 5m;
        var margin = Math.Abs(game.Points - game.OpponentPoints);
        var significance = 40m + 2m * Math.Max(0, 20 - margin) + (game.Won ? 10 : 0) + strength;
        if (evidence.Run is { } run)
            return new("scoring-run-ranking:v1", story, evidence, ScoreRun(run, significance));
        if (window.QualifiesForDrop)
            return new("scoring-drop-ranking:v1", story, evidence, ScoreDrop(window, points, significance));

        // Frequency of reaching this scoring band (30+, 40+, etc.) in the player's window.
        var threshold = points / 10 * 10;
        var below = window.Baseline.Count(row => row.Points < threshold);
        var rarity = 100m * below / window.Baseline.Count;
        var departure = Math.Clamp((points - window.PregameAverage) * 100m / 30, 0, 100);
        var magnitude = Math.Min(100m, points * 100m / 60);

        var record = points > window.PriorHigh ? 100 : points == window.PriorHigh ? 50 : 0;
        // A simple comparison with the rest of the team, capped at half the team's points.
        var narrative = Math.Min(100m, 200m * points / game.Points);

        return new("scoring-ranking:v1", story, evidence,
            new(rarity, departure, magnitude, significance, record, narrative));
    }

    private static ScoringScore ScoreRun(ScoringRun run, decimal significance)
    {
        // How rarely did the player reach even the lowest score of the run?
        var floor = run.Recent.Min(row => row.Points!.Value);
        var rarity = 100m * run.Earlier.Count(row => row.Points < floor) / run.Earlier.Count;
        var average = run.RecentAverage;
        var departure = Math.Min(100m, (average - run.EarlierAverage) * 100m / 30);
        var magnitude = Math.Min(100m, average * 100m / 60);
        var priorHigh = run.Earlier.Max(row => row.Points!.Value);
        var records = 100m * run.Recent.Count(row => row.Points > priorHigh) / run.Recent.Count;
        // A consistent run gives a clearer comparison than a spike above the floor.
        var narrative = 100m * floor / average;
        return new(rarity, departure, magnitude, significance, records, narrative);
    }

    private static ScoringScore ScoreDrop(ScoringWindow window, int points, decimal significance)
    {
        // Ties count as previous results at least as low. Measure the absolute
        // gaps from mean and median on a 30-point scale and retain the relative decline.
        var average = window.PregameAverage;
        var rarity = 100m * window.Baseline.Count(row => row.Points > points) / window.Baseline.Count;
        var departure = Math.Min(100m, (average - points) * 100m / 30);
        var magnitude = Math.Min(100m, (window.PregameMedian - points) * 100m / 30);
        var low = window.Baseline.Min(row => row.Points!.Value);
        var record = points < low ? 100 : points == low ? 50 : 0;
        var narrative = (average - points) * 100m / average;
        return new(rarity, departure, magnitude, significance, record, narrative);
    }
}
