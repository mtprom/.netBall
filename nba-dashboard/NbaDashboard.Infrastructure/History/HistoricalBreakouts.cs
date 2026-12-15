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
    // One independently enumerated competition interval, ending on the selected provider date.
    public static ScoringReplay Replay(HistoricalStageResult staged, string stagedSourceVersion,
        HistoricalCoverageExpectations expected, HistoricalStageScope season, DateOnly firstDate, DateOnly date)
    {
        var coverage = HistoricalCoverageLedger.Measure(
            new(season, new(firstDate, date), HistoricalCoverageField.Points), expected, staged, stagedSourceVersion);
        var slate = staged.Accepted.Where(g => g.Game.Scope == season && g.Game.ProviderDate == date)
            .OrderBy(g => g.CanonicalGameId, StringComparer.Ordinal).ToArray();
        var ids = Array.AsReadOnly(slate.Select(g => g.CanonicalGameId).ToArray());
        if (coverage.ContinuousVerifiedStart != firstDate || slate.Length == 0)
            return new(coverage, ids, ScoringSelection.Select([]));

        var players = slate.SelectMany(g => g.Appearances).Select(a => a.Player.PlayerId).ToHashSet();
        var rows = Rows(staged, coverage, players.Contains).ToLookup(row => row.PlayerId);
        var claims = from game in slate
                     from appearance in game.Appearances
                     where appearance.Player.Appearance is HistoricalAppearance.Played
                     from claim in Discover(staged, game, coverage, rows[appearance.Player.PlayerId])
                     select claim;
        return new(coverage, ids, ScoringSelection.Select(claims));
    }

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

        return Discover(staged, featured, coverage, Rows(staged, coverage, id => id == playerId));
    }

    private static IEnumerable<ScoringRow> Rows(HistoricalStageResult staged, HistoricalCoverageEntry coverage,
        Func<int, bool> include) =>
        from game in staged.Accepted
        where game.Game.Scope == coverage.Scope.Season &&
              game.Game.ProviderDate >= coverage.Scope.Interval.FirstDate &&
              game.Game.ProviderDate <= coverage.Scope.Interval.LastDate
        from row in game.Appearances
        where include(row.Player.PlayerId)
        select new ScoringRow(game.CanonicalGameId, game.Game.ProviderDate!.Value, row.TeamId,
            row.Player.PlayerId, (row.Player.Appearance as HistoricalAppearance.Played)?.Points.Value, row.SourceRow);

    private static IReadOnlyList<IScoringClaim> Discover(HistoricalStageResult staged, HistoricalStagedGame featured,
        HistoricalCoverageEntry coverage, IEnumerable<ScoringRow> rows)
    {
        var season = coverage.Scope.Season;
        var firstDate = coverage.Scope.Interval.FirstDate;
        var date = coverage.Scope.Interval.LastDate;
        var window = ScoringWindow.Measure(rows, featured.CanonicalGameId);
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
