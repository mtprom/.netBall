using System.Text.Json;
using System.Text.Json.Serialization;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public sealed record ScoringReplay(HistoricalCoverageEntry Coverage, IReadOnlyList<string> GameIds,
    ScoringSelection Selection)
{
    // Draft only. Withdrawals narrow an existing draft, never restore eligibility to a blocked slate.
    public ScoringCopy? WriteBreakout(GameNames names, uint seed, string? previousTemplate = null,
        IReadOnlyCollection<string>? withdrawnGames = null)
    {
        if (Coverage.ContinuousVerifiedStart is null || Coverage.Scope.Field != HistoricalCoverageField.Points ||
            Coverage.Scope.Season is not { League: HistoricalGameLeague.BaaNba, Competition: HistoricalCompetition.RegularSeason } ||
            !GameIds.Contains(names.GameId)) return null;

        var candidate = Selection.Library.SingleOrDefault(c => c.Evidence.Featured.GameId == names.GameId &&
            c.Evidence.Featured.PlayerId == names.PlayerId);
        var claim = candidate?.Story.Claims.OfType<VerifiedScoringBreakout>()
            .SingleOrDefault(c => c.Coverage == Coverage && c.Featured.Date == Coverage.Scope.Interval.LastDate);
        return claim is null ? null : ScoringCopy.Breakout(candidate!.Story.StoryId,
            claim.Fact, claim.Context.Result, claim.ClaimKey, names,
            seed, previousTemplate, withdrawnGames ?? []);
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
