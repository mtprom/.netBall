using NbaDashboard.Core.Editorial;
using NbaDashboard.Infrastructure.History;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class HistoricalCoverageLedgerTests
{
    private const string First = "0022300001";
    private const string Middle = "0022300002";
    private const string Last = "0022300003";
    private static readonly DateOnly Start = new(2023, 12, 1);
    private static readonly HistoricalStageScope Season =
        new(HistoricalGameLeague.BaaNba, HistoricalCompetition.RegularSeason, 2023);

    [Fact]
    public void RecordsCoverageByFieldAndPreservesParticipationAndSourceVersions()
    {
        var game = Game(First);
        var otherCompetition = Game("0042300001") with
        {
            Scope = Season with { Competition = HistoricalCompetition.Playoffs }
        };
        var otherLeague = game with { Scope = Season with { League = HistoricalGameLeague.Aba } };
        var outsideInterval = Game(Last, 3);
        var staged = Stage([game, otherCompetition, otherLeague, outsideInterval],
            [.. Rows(First), .. Rows(otherCompetition.RawGameId!), .. Rows(Last)]);
        var expected = Expect(game);

        var points = Measure(staged, expected);
        Assert.Equal(Start, points.ContinuousVerifiedStart);
        Assert.Equal(new HistoricalCoverage(3, 0, 0), points.Values);
        Assert.Equal(1, points.DidNotPlay);
        Assert.Equal(1, points.ExpectedGames);
        Assert.Equal(3, points.ExpectedAppearances);
        Assert.Equal("schedule-and-lineups:v1", points.ExpectedSourceVersion);
        Assert.Equal("boxes:v2", points.StagedSourceVersion);
        Assert.Empty(points.Quarantines);

        var minutes = Measure(staged, expected, HistoricalCoverageField.Minutes);
        Assert.Equal(new HistoricalCoverage(2, 1, 0), minutes.Values);
        Assert.Null(minutes.ContinuousVerifiedStart);

        var netRating = Measure(staged, expected, HistoricalCoverageField.NetRating);
        Assert.Equal(new HistoricalCoverage(0, 0, 3), netRating.Values);
        Assert.Null(netRating.ContinuousVerifiedStart);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrQuarantinedMiddleGameBreaksContinuity(bool quarantined)
    {
        var first = Game(First);
        var middle = Game(Middle, 1);
        var last = Game(Last, 2);
        var staged = quarantined
            ? Stage([first, middle, last], [.. Rows(First), .. Rows(Last)])
            : Stage([first, last], [.. Rows(First), .. Rows(Last)]);

        var entry = Measure(staged, Expect(first, middle, last));
        Assert.Equal(new HistoricalExpectedGame(Middle, Start.AddDays(1)), Assert.Single(entry.MissingGames));
        Assert.Equal(3, entry.MissingAppearances.Count);
        Assert.Equal(6, entry.Values.Recorded);
        Assert.Equal(quarantined ? 1 : 0, entry.Quarantines.Count);
        Assert.Null(entry.ContinuousVerifiedStart);
    }

    [Fact]
    public void EqualCountsCannotHideASubstitutionForAnExpectedPlayer()
    {
        var game = Game(First);
        var expected = Expect(game);
        var substituted = game with { Home = game.Home with { ExpectedPlayingPlayerIds = [1, 5] } };
        var rows = Rows(First);
        rows[1] = rows[1] with { Player = rows[1].Player with { PlayerId = 5 } };
        var entry = Measure(Stage([substituted], rows), expected);

        Assert.Empty(entry.MissingGames);
        Assert.Equal(new HistoricalAppearanceKey(First, 10, 2), Assert.Single(entry.MissingAppearances));
        Assert.Equal(new HistoricalAppearanceKey(First, 10, 5), Assert.Single(entry.UnexpectedAppearances));
        Assert.Equal(2, entry.Values.Recorded);
        Assert.Null(entry.ContinuousVerifiedStart);
    }

    [Fact]
    public void ExpectedIdOnWrongDateDoesNotSupplyExpectedValues()
    {
        var staged = Stage([Game(First, 1)], Rows(First));
        var entry = Measure(staged, Expect(Game(First)));

        Assert.Equal(Start, Assert.Single(entry.MissingGames).Date);
        Assert.Equal(Start.AddDays(1), Assert.Single(entry.UnexpectedGames).Date);
        Assert.Equal(3, entry.MissingAppearances.Count);
        Assert.Equal(entry.MissingAppearances, entry.UnexpectedAppearances);
        Assert.Equal(0, entry.Values.Recorded);
        Assert.Null(entry.ContinuousVerifiedStart);
    }

    [Fact]
    public void UnattachedSameLeagueQuarantineBlocksAnOtherwiseCompleteInterval()
    {
        var game = Game(First);
        var orphan = Rows(Middle)[0];
        var entry = Measure(Stage([game], [.. Rows(First), orphan]), Expect(game));

        Assert.Empty(entry.MissingGames);
        Assert.Equal(3, entry.Values.Recorded);
        Assert.Equal(HistoricalStageRejectionReason.OrphanAppearance, Assert.Single(entry.Quarantines).Reason);
        Assert.Null(entry.ContinuousVerifiedStart);
    }

    [Fact]
    public void NegativeRecordedMinutesBlockOnlyMinutesCoverage()
    {
        var game = Game(First);
        var rows = Rows(First);
        rows[1] = rows[1] with { Player = new(2, Played(0, HistoricalField<decimal>.Recorded(-1))) };
        var staged = Stage([game], rows);
        var expected = Expect(game);

        var minutes = Measure(staged, expected, HistoricalCoverageField.Minutes);
        Assert.Equal(new HistoricalAppearanceKey(First, 10, 2), Assert.Single(minutes.InvalidValues));
        Assert.Equal(new HistoricalCoverage(2, 0, 0), minutes.Values);
        Assert.Null(minutes.ContinuousVerifiedStart);
        Assert.Equal(Start, Measure(staged, expected).ContinuousVerifiedStart);
    }

    [Fact]
    public void SourceSumCannotCertifyAnAbsentScorelessPlayer()
    {
        var game = Game(First) with
        {
            SourceRosterOnly = true,
            Home = new(10, 7, []),
            Away = new(20, 4, [])
        };
        var rows = Rows(First).Where(row => row.Player.PlayerId != 2).ToArray();
        var staged = Stage([game], rows);
        Assert.True(Assert.Single(staged.Accepted).Game.SourceRosterOnly);
        var expected = Expect(game);
        var partial = expected with
        {
            PlayingAppearances = expected.PlayingAppearances.Where(p => p.PlayerId != 2).ToArray()
        };
        var evidence = Measure(staged, partial);
        Assert.Equal(2, evidence.Values.Recorded);
        Assert.True(evidence.SourceInventoryOnly);
        Assert.Null(evidence.ContinuousVerifiedStart);
        Assert.Single(Measure(staged, expected).MissingAppearances);
        Assert.Empty(Stage([game with { SourceRosterOnly = false }], rows).Accepted);
        Assert.Empty(Stage([game with { Home = new(10, 8, []) }], rows).Accepted);
        Assert.Empty(Stage([game], []).Accepted);
    }

    [Fact]
    public void SameProviderInventoryCannotProveACompleteInterval()
    {
        var game = Game(First);
        var evidence = Measure(Stage([game], Rows(First)), Expect(game) with { SourceInventoryOnly = true });
        Assert.Equal(3, evidence.Values.Recorded);
        Assert.Null(evidence.ContinuousVerifiedStart);
    }

    [Fact]
    public void EmptyInputsCannotVerifyAnyCoverage()
    {
        var empty = Stage([], []);
        Assert.Null(Measure(empty, Expect()).ContinuousVerifiedStart);
        Assert.Null(Measure(empty, Expect(Game(First))).ContinuousVerifiedStart);
        var noExpectations = Measure(Stage([Game(First)], Rows(First)), Expect());
        Assert.Single(noExpectations.UnexpectedGames);
        Assert.Equal(3, noExpectations.UnexpectedAppearances.Count);
        Assert.Null(noExpectations.ContinuousVerifiedStart);
    }

    private static HistoricalCoverageEntry Measure(HistoricalStageResult staged,
        HistoricalCoverageExpectations expected, HistoricalCoverageField field = HistoricalCoverageField.Points) =>
        HistoricalCoverageLedger.Measure(new(Season, new(Start, Start.AddDays(2)), field), expected, staged, "boxes:v2");

    private static HistoricalStageResult Stage(IEnumerable<HistoricalStageGame> games,
        IEnumerable<HistoricalStageAppearance> rows) => HistoricalStaging.Stage(games, rows,
        new Dictionary<int, HistoricalStageWindow>
        {
            [2023] = new(2023, new(new(2023, 10, 1), new(2024, 6, 30)))
        });

    private static HistoricalCoverageExpectations Expect(params HistoricalStageGame[] schedule) => new("schedule-and-lineups:v1",
        schedule.Select(game => new HistoricalExpectedGame(game.RawGameId!, game.ProviderDate!.Value)).ToArray(),
        schedule.SelectMany(game => new HistoricalAppearanceKey[]
        {
            new(game.RawGameId!, 10, 1), new(game.RawGameId!, 10, 2), new(game.RawGameId!, 20, 4)
        }).ToArray());

    private static HistoricalStageGame Game(string id, int dayOffset = 0) =>
        new("games:" + id, id, Season, Start.AddDays(dayOffset), new(10, 7, [1, 2]), new(20, 4, [4]));

    private static HistoricalStageAppearance[] Rows(string id) =>
    [
        new("players:1", id, Season.League, 10, new(1, Played(7, HistoricalField<decimal>.Recorded(0)))),
        new("players:2", id, Season.League, 10, new(2, Played(0, HistoricalField<decimal>.Unknown))),
        new("players:3", id, Season.League, 10, new(3, new HistoricalAppearance.DidNotPlay())),
        new("players:4", id, Season.League, 20, new(4, Played(4, HistoricalField<decimal>.Recorded(12))))
    ];

    private static HistoricalAppearance Played(int points, HistoricalField<decimal> minutes) =>
        new HistoricalAppearance.Played(HistoricalField<int>.Recorded(points), minutes,
            HistoricalField<decimal>.Unrecorded);
}
