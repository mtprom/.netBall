using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public sealed record VerifiedScoringBreakout(ScoringBreakout Fact, HistoricalCoverageEntry Coverage)
    : IScoringClaim
{
    public ScoringRow Featured => Fact.Featured;
    public string ClaimKey => FormattableString.Invariant(
        $"{Fact.RuleVersion}:{Coverage.Scope.Interval.FirstDate:yyyyMMdd}");
}

public sealed record VerifiedScoringVolume(ScoringWindow Fact, HistoricalCoverageEntry Coverage)
    : IScoringClaim
{
    public ScoringRow Featured => Fact.Featured;
    public string ClaimKey => FormattableString.Invariant(
        $"scoring-volume:v1:{Coverage.Scope.Interval.FirstDate:yyyyMMdd}");
}

public static class HistoricalBreakouts
{
    // Expectations enumerate the independent schedule and playing rosters from
    // firstDate through the featured provider date. No career scope is implied.
    public static VerifiedScoringBreakout? Find(HistoricalStageResult staged, string stagedSourceVersion,
        HistoricalCoverageExpectations expected, DateOnly firstDate, string featuredGameId, int playerId) =>
        FindClaims(staged, stagedSourceVersion, expected, firstDate, featuredGameId, playerId)
            .OfType<VerifiedScoringBreakout>().SingleOrDefault();

    public static IReadOnlyList<IScoringClaim> FindClaims(HistoricalStageResult staged, string stagedSourceVersion,
        HistoricalCoverageExpectations expected, DateOnly firstDate, string featuredGameId, int playerId)
    {
        var featured = staged.Accepted.SingleOrDefault(game => game.CanonicalGameId == featuredGameId);
        if (featured?.Game.ProviderDate is not DateOnly date || date <= firstDate) return [];

        var season = featured.Game.Scope;
        var coverage = HistoricalCoverageLedger.Measure(
            new(season, new(firstDate, date), HistoricalCoverageField.Points), expected, staged, stagedSourceVersion);
        if (coverage.ContinuousVerifiedStart != firstDate) return [];

        var rows = from game in staged.Accepted
                   where game.Game.Scope == season && game.Game.ProviderDate >= firstDate &&
                         game.Game.ProviderDate <= date
                   from row in game.Appearances
                   where row.Player.PlayerId == playerId
                   select new ScoringRow(game.CanonicalGameId, game.Game.ProviderDate!.Value, row.TeamId,
                       playerId, (row.Player.Appearance as HistoricalAppearance.Played)?.Points.Value, row.SourceRow);
        var window = ScoringWindow.Measure(rows, featuredGameId);
        if (window is null) return [];

        var claims = new List<IScoringClaim>();
        if (window.Breakout() is { } breakout)
            claims.Add(new VerifiedScoringBreakout(breakout, coverage));
        if (window.QualifiesForVolume)
            claims.Add(new VerifiedScoringVolume(window, coverage));
        return claims.AsReadOnly();
    }
}
