using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public enum HistoricalCoverageField { Points, Minutes, NetRating }

public sealed record HistoricalCoverageScope(HistoricalStageScope Season, HistoricalSeasonWindow Interval,
    HistoricalCoverageField Field);

public sealed record HistoricalExpectedGame(string CanonicalGameId, DateOnly Date);

public sealed record HistoricalAppearanceKey(string CanonicalGameId, int TeamId, int PlayerId);

public sealed record HistoricalCoverageExpectations(string SourceVersion,
    IReadOnlyList<HistoricalExpectedGame> Games, IReadOnlyList<HistoricalAppearanceKey> PlayingAppearances,
    bool SourceInventoryOnly = false);

public sealed record HistoricalCoverageEntry(HistoricalCoverageScope Scope, string ExpectedSourceVersion,
    string StagedSourceVersion, int ExpectedGames, int ExpectedAppearances, HistoricalCoverage Values, int DidNotPlay,
    IReadOnlyList<HistoricalExpectedGame> MissingGames, IReadOnlyList<HistoricalExpectedGame> UnexpectedGames,
    IReadOnlyList<HistoricalAppearanceKey> MissingAppearances, IReadOnlyList<HistoricalAppearanceKey> UnexpectedAppearances,
    IReadOnlyList<HistoricalAppearanceKey> InvalidValues, IReadOnlyList<HistoricalStageRejection> Quarantines,
    bool SourceInventoryOnly)
{
    public DateOnly? ContinuousVerifiedStart =>
        !SourceInventoryOnly && ExpectedGames > 0 && ExpectedAppearances > 0 &&
        MissingGames.Count == 0 && UnexpectedGames.Count == 0 &&
        MissingAppearances.Count == 0 && UnexpectedAppearances.Count == 0 &&
        InvalidValues.Count == 0 && Quarantines.Count == 0 &&
        Values.Recorded == ExpectedAppearances
            ? Scope.Interval.FirstDate
            : null;
}

public static class HistoricalCoverageLedger
{
    // Expectations must independently enumerate the full interval, including game dates
    // and playing identities. DNP rows are outside the playing denominator. A game
    // on the wrong date makes its playing keys both missing and unexpected.
    public static HistoricalCoverageEntry Measure(HistoricalCoverageScope scope, HistoricalCoverageExpectations expected,
        HistoricalStageResult staged, string stagedSourceVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expected.SourceVersion);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedSourceVersion);
        if (scope.Interval.FirstDate > scope.Interval.LastDate)
            throw new ArgumentException("Coverage interval is reversed.", nameof(scope));

        var expectedIds = expected.Games.Select(game => game.CanonicalGameId).ToHashSet();
        var expectedKeys = expected.PlayingAppearances.ToHashSet();
        if (expectedIds.Count != expected.Games.Count || expectedKeys.Count != expected.PlayingAppearances.Count ||
            expected.Games.Any(game => !InInterval(game.Date)) ||
            expectedKeys.Any(key => !expectedIds.Contains(key.CanonicalGameId) || key.TeamId <= 0 || key.PlayerId <= 0) ||
            !expectedIds.SetEquals(expectedKeys.Select(key => key.CanonicalGameId)))
            throw new ArgumentException("Expected games must have unique keys, in-scope dates and playing identities.",
                nameof(expected));

        Func<HistoricalAppearance.Played, HistoricalFieldState> field = scope.Field switch
        {
            HistoricalCoverageField.Points => row => row.Points.State,
            HistoricalCoverageField.Minutes => row => row.Minutes.State,
            HistoricalCoverageField.NetRating => row => row.NetRating.State,
            _ => throw new ArgumentOutOfRangeException(nameof(scope))
        };

        var inScope = staged.Accepted.Where(row => row.Game.Scope == scope.Season &&
            row.Game.ProviderDate is { } date && InInterval(date)).ToArray();
        var actualGames = inScope.Select(row => new HistoricalExpectedGame(row.CanonicalGameId,
            row.Game.ProviderDate!.Value)).ToArray();
        var matchingGames = actualGames.Intersect(expected.Games).ToHashSet();
        var played = new Dictionary<HistoricalAppearanceKey, HistoricalAppearance.Played>();
        var unexpectedAppearances = new List<HistoricalAppearanceKey>();
        int didNotPlay = 0;
        foreach (var row in inScope)
        {
            var datedGame = new HistoricalExpectedGame(row.CanonicalGameId, row.Game.ProviderDate!.Value);
            var matchesExpectedGame = matchingGames.Contains(datedGame);
            foreach (var appearance in row.Appearances)
            {
                if (appearance.Player.Appearance is HistoricalAppearance.Played line)
                {
                    var key = new HistoricalAppearanceKey(row.CanonicalGameId, appearance.TeamId, appearance.Player.PlayerId);
                    if (matchesExpectedGame && expectedKeys.Contains(key))
                        played.Add(key, line);
                    else
                        unexpectedAppearances.Add(key);
                }
                else if (matchesExpectedGame && appearance.Player.Appearance is HistoricalAppearance.DidNotPlay)
                    didNotPlay++;
            }
        }

        var invalidValues = scope.Field == HistoricalCoverageField.Minutes
            ? played.Where(pair => pair.Value.Minutes.Value < 0).Select(pair => pair.Key).ToHashSet()
            : [];
        var matchingStates = played.Where(pair => !invalidValues.Contains(pair.Key))
            .Select(pair => field(pair.Value)).ToLookup(state => state);
        var values = new HistoricalCoverage(matchingStates[HistoricalFieldState.Recorded].Count(),
            matchingStates[HistoricalFieldState.Unknown].Count(), matchingStates[HistoricalFieldState.Unrecorded].Count());

        return new(scope, expected.SourceVersion, stagedSourceVersion, expectedIds.Count, expectedKeys.Count, values,
            didNotPlay, Array.AsReadOnly(expected.Games.Except(actualGames).ToArray()),
            Array.AsReadOnly(actualGames.Except(expected.Games).ToArray()),
            Array.AsReadOnly(expected.PlayingAppearances.Except(played.Keys).ToArray()),
            unexpectedAppearances.AsReadOnly(), Array.AsReadOnly(invalidValues.ToArray()),
            Array.AsReadOnly(staged.Rejected.Where(BlocksScope).ToArray()),
            expected.SourceInventoryOnly || inScope.Any(row => row.Game.SourceRosterOnly));

        bool InInterval(DateOnly date) => date >= scope.Interval.FirstDate && date <= scope.Interval.LastDate;

        bool BlocksScope(HistoricalStageRejection row)
        {
            // A matching expected ID can expose bad scope or date metadata. Unattached
            // rows in the same league lack date evidence, so they block conservatively.
            if (row.Games.Count == 0)
                return row.Appearances.Any(appearance => appearance.League == scope.Season.League);

            return row.Games.Any(game => game.Scope.League == scope.Season.League &&
                (row.CanonicalGameId is { } id && expectedIds.Contains(id) ||
                 game.Scope == scope.Season && (game.ProviderDate is not { } date || InInterval(date))));
        }
    }
}
