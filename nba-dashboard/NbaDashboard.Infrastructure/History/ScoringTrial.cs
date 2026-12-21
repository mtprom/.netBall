using System.Text.Json.Serialization;

namespace NbaDashboard.Infrastructure.History;

public sealed record ScoringSummary(string? PlayerName, int Points, decimal PregameAverage, int PriorAppearances);

public sealed class ScoringTrial
{
    public bool Anonymous { get; }
    public ScoringSummary Left { get; }
    public ScoringSummary Right { get; }

    // Retain the mapping for private choice recording only.
    [JsonIgnore] public ScoringComparison Pair { get; }
    [JsonIgnore] public bool Swapped { get; }

    internal TrainerStoryRevision DisplayLeft => Swapped ? Pair.Right : Pair.Left;
    internal TrainerStoryRevision DisplayRight => Swapped ? Pair.Left : Pair.Right;

    public ScoringDecision Decide(TrialChoice choice, string samplingReason, string activeModelVersion,
        DateTimeOffset decidedAt) => new(this, choice, samplingReason, activeModelVersion, decidedAt);

    internal ScoringTrial(ScoringComparison pair, bool anonymous, bool swapped, Func<int, string> playerName)
    {
        Pair = pair;
        Anonymous = anonymous;
        Swapped = swapped;
        Left = Summary(DisplayLeft);
        Right = Summary(DisplayRight);

        ScoringSummary Summary(TrainerStoryRevision revision)
        {
            var window = revision.Candidate.Evidence.Window;
            var name = anonymous ? null : playerName(window.Featured.PlayerId);
            if (!anonymous && string.IsNullOrWhiteSpace(name))
                throw new InvalidOperationException("Identified trials require both player names.");

            return new(name, window.Featured.Points!.Value, window.PregameAverage, window.Baseline.Count);
        }
    }
}

// One sequential stream per trainer session, starting identified.
public sealed class ScoringTrialSession(Func<int, string> playerName, Random? random = null)
{
    private bool anonymous;

    public ScoringTrial Next(ScoringComparison pair)
    {
        var swapped = (random ?? Random.Shared).Next(2) == 1;
        var trial = new ScoringTrial(pair, anonymous, swapped, playerName);
        anonymous = !anonymous;
        return trial;
    }
}
