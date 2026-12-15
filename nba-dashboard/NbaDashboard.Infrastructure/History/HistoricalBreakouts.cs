using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public sealed record VerifiedScoringBreakout(ScoringBreakout Fact, HistoricalCoverageEntry Coverage,
    ScoringContext Context)
    : IScoringClaim
{
    public ScoringWindow Window => Fact;
    public ScoringRow Featured => Fact.Featured;
    public string ClaimKey => FormattableString.Invariant(
        $"{Fact.RuleVersion}:{Coverage.Scope.Interval.FirstDate:yyyyMMdd}");
}

public sealed record VerifiedScoringVolume(ScoringWindow Fact, HistoricalCoverageEntry Coverage,
    ScoringContext Context)
    : IScoringClaim
{
    public ScoringWindow Window => Fact;
    public ScoringRow Featured => Fact.Featured;
    public string ClaimKey => FormattableString.Invariant(
        $"scoring-volume:v1:{Coverage.Scope.Interval.FirstDate:yyyyMMdd}");
}

public sealed record VerifiedScoringDrop(ScoringWindow Fact, HistoricalCoverageEntry Coverage,
    ScoringContext Context)
    : IScoringClaim
{
    public ScoringWindow Window => Fact;
    public ScoringRow Featured => Fact.Featured;
    public string ClaimKey => FormattableString.Invariant(
        $"scoring-drop:v1:{Coverage.Scope.Interval.FirstDate:yyyyMMdd}");
}

public sealed record VerifiedScoringRun(ScoringWindow Window, ScoringRun Run,
    HistoricalCoverageEntry Coverage, ScoringContext Context) : IScoringClaim
{
    public ScoringRow Featured => Window.Featured;
    public string ClaimKey => FormattableString.Invariant(
        $"scoring-run:v1:{Coverage.Scope.Interval.FirstDate:yyyyMMdd}");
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

        var breakout = window.Breakout();
        var drop = window.QualifiesForDrop;
        var run = window.Run();
        if (run is null && breakout is null && !window.QualifiesForVolume && !drop) return [];

        var result = ResultFor(featured, window.Featured.TeamId);
        var opponent = result.OpponentId;
        var history = staged.Accepted
            .Where(g => g.Game.Scope == season && g.Game.ProviderDate >= firstDate &&
                g.Game.ProviderDate < date && (g.Game.Home.TeamId == opponent || g.Game.Away.TeamId == opponent))
            .Select(g => ResultFor(g, opponent))
            .OrderBy(g => g.Date).ThenBy(g => g.GameId, StringComparer.Ordinal).ToArray();
        var context = new ScoringContext(result, Array.AsReadOnly(history));

        var claims = new List<IScoringClaim>();
        if (breakout is not null)
            claims.Add(new VerifiedScoringBreakout(breakout, coverage, context));
        if (window.QualifiesForVolume)
            claims.Add(new VerifiedScoringVolume(window, coverage, context));
        if (drop)
            claims.Add(new VerifiedScoringDrop(window, coverage, context));
        if (run is not null)
            claims.Add(new VerifiedScoringRun(window, run, coverage, context));
        return claims.AsReadOnly();
    }

    private static ScoringResult ResultFor(HistoricalStagedGame staged, int teamId)
    {
        var game = staged.Game;
        var (team, opponent) = game.Home.TeamId == teamId ? (game.Home, game.Away) : (game.Away, game.Home);
        return new(staged.CanonicalGameId, game.ProviderDate!.Value, teamId, team.Points,
            opponent.TeamId, opponent.Points, game.SourceRow);
    }
}
