using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public enum TrialChoice { Left = 1, Right, Both, Neither, Skip }

public enum PreferenceReason
{
    Surprise = 1, HistoricalImportance, NarrativeQuality, StatisticalStrength, PlayerInterest, RepresentationOfTheNight
}

[Flags]
public enum DiscoveryFlags
{
    None = 0,
    ArtificialQualifiers = 1,
    MisleadingComparison = 2,
    InsufficientContext = 4,
    Other = 8
}

public sealed record DecisionStory(string StoryId, string Revision, ScoringScore Features);

// Private training event. Sides follow the display order even for anonymous trials.
public sealed class ScoringDecision
{
    public DecisionStory Left { get; }
    public DecisionStory Right { get; }
    public bool Swapped { get; }
    public bool Anonymous { get; }
    public TrialChoice Choice { get; }
    public string SamplingReason { get; }
    public string ActiveModelVersion { get; }
    public DateTimeOffset DecidedAtUtc { get; }

    public PreferenceReason? Reason { get; private set; }
    public DiscoveryFlags LeftFlags { get; private set; }
    public DiscoveryFlags RightFlags { get; private set; }

    public void AddFeedback(PreferenceReason? reason = null, DiscoveryFlags left = DiscoveryFlags.None,
        DiscoveryFlags right = DiscoveryFlags.None)
    {
        const DiscoveryFlags known = DiscoveryFlags.ArtificialQualifiers | DiscoveryFlags.MisleadingComparison |
            DiscoveryFlags.InsufficientContext | DiscoveryFlags.Other;
        if (reason.HasValue && !Enum.IsDefined(reason.Value))
            throw new ArgumentOutOfRangeException(nameof(reason));
        if ((left & ~known) != 0)
            throw new ArgumentOutOfRangeException(nameof(left));
        if ((right & ~known) != 0)
            throw new ArgumentOutOfRangeException(nameof(right));

        Reason = reason ?? Reason;
        LeftFlags |= left;
        RightFlags |= right;
    }

    public string? WinningRevision => Choice switch
    {
        TrialChoice.Left => Left.Revision,
        TrialChoice.Right => Right.Revision,
        _ => null
    };

    internal ScoringDecision(ScoringTrial trial, TrialChoice choice, string samplingReason,
        string activeModelVersion, DateTimeOffset decidedAt, bool reverseDisplay = false)
        : this(Snapshot(reverseDisplay ? trial.DisplayRight : trial.DisplayLeft),
            Snapshot(reverseDisplay ? trial.DisplayLeft : trial.DisplayRight),
            trial.Swapped ^ reverseDisplay, trial.Anonymous, choice, samplingReason, activeModelVersion, decidedAt) { }

    internal static DecisionStory Snapshot(TrainerStoryRevision story) =>
        new(story.Candidate.Story.StoryId, story.Revision, story.Candidate.Score);

    internal ScoringDecision(DecisionStory left, DecisionStory right, bool swapped, bool anonymous,
        TrialChoice choice, string samplingReason, string activeModelVersion, DateTimeOffset decidedAt)
    {
        if (!Enum.IsDefined(choice))
            throw new ArgumentOutOfRangeException(nameof(choice));
        ArgumentException.ThrowIfNullOrWhiteSpace(samplingReason);
        ArgumentException.ThrowIfNullOrWhiteSpace(activeModelVersion);

        Left = left;
        Right = right;
        Swapped = swapped;
        Anonymous = anonymous;
        Choice = choice;
        SamplingReason = samplingReason;
        ActiveModelVersion = activeModelVersion;
        DecidedAtUtc = decidedAt.ToUniversalTime();
    }
}
