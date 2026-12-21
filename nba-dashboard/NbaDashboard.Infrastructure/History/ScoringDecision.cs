using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public enum TrialChoice { Left = 1, Right, Both, Neither, Skip }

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

    public string? WinningRevision => Choice switch
    {
        TrialChoice.Left => Left.Revision,
        TrialChoice.Right => Right.Revision,
        _ => null
    };

    internal ScoringDecision(ScoringTrial trial, TrialChoice choice, string samplingReason,
        string activeModelVersion, DateTimeOffset decidedAt)
    {
        if (!Enum.IsDefined(choice))
            throw new ArgumentOutOfRangeException(nameof(choice));
        ArgumentException.ThrowIfNullOrWhiteSpace(samplingReason);
        ArgumentException.ThrowIfNullOrWhiteSpace(activeModelVersion);

        Left = Snapshot(trial.DisplayLeft);
        Right = Snapshot(trial.DisplayRight);
        Swapped = trial.Swapped;
        Anonymous = trial.Anonymous;
        Choice = choice;
        SamplingReason = samplingReason;
        ActiveModelVersion = activeModelVersion;
        DecidedAtUtc = decidedAt.ToUniversalTime();

        static DecisionStory Snapshot(TrainerStoryRevision story) =>
            new(story.Candidate.Story.StoryId, story.Revision, story.Candidate.Score);
    }
}
