using System.Text.Json;
using System.Text.Json.Serialization;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public sealed record ScoringLeadComparison(RankedScoringStory? Baseline, RankedScoringStory? Candidate)
{
    public bool Changed => Baseline?.Story.StoryId != Candidate?.Story.StoryId;
}

public sealed record ScoringReplay(HistoricalCoverageEntry Coverage, IReadOnlyList<string> GameIds,
    ScoringSelection Selection)
{
    public TrainerStoryRevision TrainerStory(string storyId) => new(this, storyId);

    public ScoringLeadComparison CompareLead(ScoringCandidate model)
    {
        // Model scores are log odds. Keep the replay's eligibility and ranking tie breakers.
        var lead = Selection.Decisions
            .Where(d => d.LeadReason != LeadDecision.BelowLeadThreshold)
            .Select(d => d.Candidate)
            .OrderByDescending(c => model.Score(c.Score))
            .ThenByDescending(c => c.Evidence.Window.Baseline.Count)
            .ThenBy(c => c.Story.StoryId, StringComparer.Ordinal)
            .FirstOrDefault();
        return new(Selection.Lead, lead);
    }

    // Offline inspection only. Claims in each group share a window and game context.
    public string Explain() => JsonSerializer.Serialize(new
    {
        Coverage.Scope,
        Coverage.ExpectedSourceVersion,
        Coverage.StagedSourceVersion,
        Coverage.ExpectedGames,
        Coverage.ExpectedAppearances,
        Coverage.Values,
        Coverage.DidNotPlay,
        Coverage.SourceInventoryOnly,
        Coverage.ContinuousVerifiedStart,
        MissingGames = Coverage.MissingGames.Count,
        UnexpectedGames = Coverage.UnexpectedGames.Count,
        MissingAppearances = Coverage.MissingAppearances.Count,
        UnexpectedAppearances = Coverage.UnexpectedAppearances.Count,
        Quarantines = Coverage.Quarantines.Count,
        GameIds,
        Selection.Version,
        Selection.PublicationThreshold,
        Selection.LeadThreshold,
        Order = "Highest total, then most prior appearances, then ordinal story ID",
        Decisions = Selection.Decisions.Select(d => new
        {
            d.Rank,
            d.Candidate.Story.StoryId,
            Claims = d.Candidate.Story.Claims.Select(c => c.ClaimKey),
            ScoredClaim = d.Candidate.Evidence.ClaimKey,
            d.Candidate.Version,
            d.Candidate.Score,
            d.LeadReason,
            d.Placement,
            d.Candidate.Evidence.Window,
            Run = d.Candidate.Story.Claims.Select(c => c.Run).FirstOrDefault(r => r != null),
            d.Candidate.Evidence.Context
        })
    }, new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } });
}
