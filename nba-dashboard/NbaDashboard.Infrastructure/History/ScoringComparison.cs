using System.Security.Cryptography;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

// Private offline trainer input. Keep the original ranked evidence and decimal features together.
public sealed class TrainerStoryRevision
{
    public RankedScoringStory Candidate { get; }
    public string Revision { get; }

    internal (string GameId, int PlayerId) Performance =>
        (Candidate.Evidence.Featured.GameId, Candidate.Evidence.Featured.PlayerId);

    public static (IReadOnlyList<TrainerStoryRevision> Training, IReadOnlyList<TrainerStoryRevision> Evaluation)
        Split(IEnumerable<TrainerStoryRevision> stories, DateOnly evaluationStart)
    {
        var sets = stories.ToLookup(s => s.Candidate.Evidence.Featured.Date >= evaluationStart);
        var training = sets[false];
        var evaluation = sets[true];
        if (training.Select(s => s.Performance).Intersect(evaluation.Select(s => s.Performance)).Any())
            throw new ArgumentException("A performance spans training and evaluation.", nameof(stories));

        return (training.ToArray(), evaluation.ToArray());
    }

    internal TrainerStoryRevision(ScoringReplay replay, string storyId)
    {
        Candidate = replay.Selection.Decisions.SingleOrDefault(d => d.Candidate.Story.StoryId == storyId)
            ?.Candidate ?? throw new ArgumentException("Story absent from replay.", nameof(storyId));

        // Fingerprint the ordered claims and selected angle independently of slate placement.
        var snapshot = JsonSerializer.SerializeToUtf8Bytes(new
        {
            replay.Coverage.Scope,
            replay.Coverage.ExpectedSourceVersion,
            replay.Coverage.StagedSourceVersion,
            Candidate.Story,
            Candidate.Evidence.ClaimKey,
            Candidate.Version,
            Candidate.Score
        });
        Revision = "scoring-story:v1:" + Convert.ToHexString(SHA256.HashData(snapshot));
    }
}

public sealed class ScoringComparison
{
    public TrainerStoryRevision Left { get; }
    public TrainerStoryRevision Right { get; }

    public ScoringComparison(TrainerStoryRevision left, TrainerStoryRevision right)
    {
        if (left.Performance == right.Performance)
            throw new ArgumentException("Compare two distinct performances.", nameof(right));

        Left = left;
        Right = right;
    }
}
