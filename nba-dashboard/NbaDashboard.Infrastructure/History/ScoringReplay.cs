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
    // Draft only. Withdrawals narrow an existing draft, never restore eligibility to a blocked slate.
    public ScoringCopy? WriteBreakout(GameNames names, uint seed, string? previousTemplate = null,
        IReadOnlyCollection<string>? withdrawnGames = null) =>
        Draft(names, seed, previousTemplate, withdrawnGames, breakoutOnly: true);

    public ScoringCopy? Write(GameNames names, uint seed, string? previousTemplate = null,
        IReadOnlyCollection<string>? withdrawnGames = null) =>
        Draft(names, seed, previousTemplate, withdrawnGames, breakoutOnly: false);

    private ScoringCopy? Draft(GameNames names, uint seed, string? previousTemplate,
        IReadOnlyCollection<string>? withdrawnGames, bool breakoutOnly)
    {
        if (Coverage.ContinuousVerifiedStart != Coverage.Scope.Interval.FirstDate || Coverage.Scope.Field != HistoricalCoverageField.Points ||
            Coverage.Scope.Season is not { League: HistoricalGameLeague.BaaNba, Competition: HistoricalCompetition.RegularSeason } ||
            !GameIds.Contains(names.GameId)) return null;

        var candidate = Selection.Library.SingleOrDefault(c => c.Evidence.Featured.GameId == names.GameId &&
            c.Evidence.Featured.PlayerId == names.PlayerId);
        if (candidate is null) return null;
        var claim = candidate.Evidence;
        if (breakoutOnly && claim is not VerifiedScoringBreakout) return null;
        if (claim.Featured.Date != Coverage.Scope.Interval.LastDate) return null;
        var coverage = claim switch
        {
            VerifiedScoringBreakout b => b.Coverage,
            VerifiedScoringVolume v => v.Coverage,
            VerifiedScoringDrop d => d.Coverage,
            VerifiedScoringRun r => r.Coverage,
            _ => null
        };
        return coverage == Coverage ? ScoringCopy.Draft(candidate.Story.StoryId, claim, names,
            seed, previousTemplate, withdrawnGames ?? []) : null;
    }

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
