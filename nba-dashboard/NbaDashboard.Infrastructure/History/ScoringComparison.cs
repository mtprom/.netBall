using System.Security.Cryptography;
using System.Text.Json;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

// Private offline trainer input. Keep the original ranked evidence and decimal features together.
public sealed class TrainerStoryRevision
{
    public RankedScoringStory Candidate { get; }
    public string Revision { get; }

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
        var a = left.Candidate.Evidence.Featured;
        var b = right.Candidate.Evidence.Featured;
        if (a.GameId == b.GameId && a.PlayerId == b.PlayerId)
            throw new ArgumentException("Compare two distinct performances.", nameof(right));

        Left = left;
        Right = right;
    }
}
