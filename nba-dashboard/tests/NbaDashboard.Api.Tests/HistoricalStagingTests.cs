using NbaDashboard.Core.Editorial;
using NbaDashboard.Infrastructure.History;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class HistoricalStagingTests
{
    [Fact]
    public void RepeatablePassPreservesScopesAndFieldStates()
    {
        var regular = Game("0022300001");
        var playoff = Game("0042300001", HistoricalCompetition.Playoffs);
        var early = Game("0024600001") with
        {
            Scope = new(HistoricalGameLeague.BaaNba, HistoricalCompetition.RegularSeason, 1946),
            ProviderDate = new(1946, 12, 1)
        };
        var aba = Game(regular.RawGameId!) with { Scope = regular.Scope with { League = HistoricalGameLeague.Aba } };
        var earlyRows = Rows("24600001");
        earlyRows[0] = earlyRows[0] with
        {
            Player = new(1, new HistoricalAppearance.Played(HistoricalField<int>.Unknown,
                HistoricalField<decimal>.Unknown, HistoricalField<decimal>.Unrecorded))
        };
        var completeEarly = early with { SourceRow = "games:2", RawGameId = "0024600002" };
        HistoricalStageGame[] games = [regular, playoff, early, completeEarly, aba];
        HistoricalStageAppearance[] rows =
        [
            .. Rows("22300001"), .. Rows("42300001"), .. earlyRows, .. Rows("24600002"),
            Rows("22300001")[0] with { League = HistoricalGameLeague.Aba }
        ];

        foreach (var result in new[] { Stage(games, rows), Stage(games.Reverse(), rows.Reverse()) })
        {
            Assert.Equal(3, result.Accepted.Count);
            var stagedRegular = Assert.Single(result.Accepted, staged => staged.Game.Scope == regular.Scope);
            Assert.Equal(regular.RawGameId, stagedRegular.CanonicalGameId);
            Assert.Equal(7, stagedRegular.Game.Home.Points);
            Assert.Equal(4, stagedRegular.Game.Away.Points);
            Assert.Single(result.Accepted, staged => staged.Game.Scope == playoff.Scope);
            var stagedEarly = Assert.Single(result.Accepted, staged => staged.Game.Scope == early.Scope);
            Assert.Equal(completeEarly.RawGameId, stagedEarly.CanonicalGameId);

            var appearances = stagedRegular.Appearances.Select(row => row.Player.Appearance).ToArray();
            Assert.Contains(appearances, row => row is HistoricalAppearance.DidNotPlay);
            Assert.Equal(new HistoricalCoverage(3, 0, 0), HistoricalCoverage.Count(appearances, row => row.Points));
            Assert.Equal(new HistoricalCoverage(0, 0, 3), HistoricalCoverage.Count(appearances, row => row.NetRating));
            var scoreless = Assert.Single(appearances.OfType<HistoricalAppearance.Played>(),
                row => row.Points.Value == 0);
            Assert.Equal(HistoricalFieldState.Recorded, scoreless.Points.State);

            Assert.Equal(3, result.Rejected.Count);
            var earlyRejection = Assert.Single(result.Rejected, rejection => rejection.CanonicalGameId == early.RawGameId);
            Assert.Equal(HistoricalPointsStatus.IncompleteEvidence, earlyRejection.HomePoints?.Status);
            Assert.Equal(7, earlyRejection.HomePoints?.TeamPoints);
            Assert.Equal(HistoricalPointsStatus.Verified, earlyRejection.AwayPoints?.Status);
            Assert.Contains(earlyRows[0], earlyRejection.Appearances);
            Assert.Equal(2, result.Rejected.Count(rejection =>
                rejection.Reason == HistoricalStageRejectionReason.UnsupportedGameId));
        }
    }

    [Theory]
    [InlineData("0042300001")]
    [InlineData("0052300001")]
    [InlineData("0062300001")]
    public void NonRegularGameCannotEnterRegularSeason(string id)
    {
        var result = Stage([Game(id)], Rows(id));
        Assert.Empty(result.Accepted);
        Assert.Equal(HistoricalStageRejectionReason.CompetitionMismatch, Assert.Single(result.Rejected).Reason);
    }

    [Theory]
    [InlineData(2022, 2023)]
    [InlineData(2023, 2022)]
    public void WrongSeasonWindowIsQuarantinedEvenWhenGameDateFits(int declaredYear, int firstYear)
    {
        const string id = "0022300001";
        var window = new HistoricalStageWindow(declaredYear, new(new(firstYear, 10, 1), new(2024, 6, 30)));
        var result = HistoricalStaging.Stage([Game(id)], Rows(id),
            new Dictionary<int, HistoricalStageWindow> { [2023] = window });
        Assert.Empty(result.Accepted);
        var rejection = Assert.Single(result.Rejected);
        Assert.Equal(HistoricalGameSeasonStatus.InvalidSeasonWindow, rejection.SeasonStatus);
        Assert.Equal(window, rejection.Window);
    }

    [Fact]
    public void DeclaredSeasonMustMatchGameId()
    {
        const string id = "0024600001";
        var result = Stage([Game(id)], Rows(id));
        Assert.Empty(result.Accepted);
        Assert.Equal(HistoricalGameSeasonStatus.MissingSeasonWindow, Assert.Single(result.Rejected).SeasonStatus);
    }

    [Fact]
    public void CanonicalCollisionQuarantinesBothRowsAndOrphanRemainsVisible()
    {
        const string id = "0022300001";
        var result = Stage([Game(id), Game("22300001") with { SourceRow = "games:2" }],
            [.. Rows("22300001"), Rows("22300002")[0]]);
        Assert.Empty(result.Accepted);
        var collision = Assert.Single(result.Rejected, row => row.Reason == HistoricalStageRejectionReason.DuplicateGame);
        Assert.Equal(id, collision.CanonicalGameId);
        Assert.Equal(2, collision.Games.Count);
        Assert.Equal(4, collision.Appearances.Count);
        Assert.Single(result.Rejected, row => row.Reason == HistoricalStageRejectionReason.OrphanAppearance);
    }

    [Fact]
    public void PointsConflictRetainsIndependentScoreAndReplays()
    {
        const string id = "0022300001";
        var game = Game(id);
        var result = Stage([game with { Home = game.Home with { Points = 8 } }], Rows(id));
        Assert.Empty(result.Accepted);
        var rejected = Assert.Single(result.Rejected);
        Assert.Equal(new HistoricalPointsReconciliation(8, 7, HistoricalPointsStatus.ConflictingTotals),
            rejected.HomePoints);
        var replay = HistoricalStaging.Stage(rejected.Games, rejected.Appearances,
            new Dictionary<int, HistoricalStageWindow> { [2023] = Assert.IsType<HistoricalStageWindow>(rejected.Window) });
        Assert.Empty(replay.Accepted);
        Assert.Equal(rejected.HomePoints, Assert.Single(replay.Rejected).HomePoints);
    }

    [Fact]
    public void PlayerCannotAppearForBothTeams()
    {
        const string id = "0022300001";
        var game = Game(id);
        var rows = Rows(id);
        rows[3] = rows[3] with { Player = rows[3].Player with { PlayerId = 1 } };
        var result = Stage([game with { Away = game.Away with { ExpectedPlayingPlayerIds = [1] } }], rows);
        Assert.Empty(result.Accepted);
        Assert.Equal(HistoricalStageRejectionReason.DuplicatePlayer, Assert.Single(result.Rejected).Reason);
    }

    [Fact]
    public void EmptyInputAndGameWithoutAppearancesYieldNoAcceptedEvidence()
    {
        var empty = Stage([], []);
        Assert.Empty(empty.Accepted);
        Assert.Empty(empty.Rejected);
        var result = Stage([Game("0022300001")], []);
        Assert.Empty(result.Accepted);
        Assert.Equal(HistoricalPointsStatus.IncompleteEvidence, Assert.Single(result.Rejected).HomePoints?.Status);
    }

    private static HistoricalStageResult Stage(IEnumerable<HistoricalStageGame> games,
        IEnumerable<HistoricalStageAppearance> rows) => HistoricalStaging.Stage(games, rows,
        new Dictionary<int, HistoricalStageWindow>
        {
            [2023] = new(2023, new(new(2023, 10, 1), new(2024, 6, 30))),
            [1946] = new(1946, new(new(1946, 11, 1), new(1947, 4, 30)))
        });

    private static HistoricalStageGame Game(string id, HistoricalCompetition competition = HistoricalCompetition.RegularSeason)
        => new("games:1", id, new(HistoricalGameLeague.BaaNba, competition, 2023),
            competition == HistoricalCompetition.Playoffs ? new(2024, 5, 1) : new(2023, 12, 1),
            new(10, 7, [1, 2]), new(20, 4, [4]));

    private static HistoricalStageAppearance[] Rows(string id) =>
    [
        new("players:1", id, HistoricalGameLeague.BaaNba, 10, new(1, Played(7))),
        new("players:2", id, HistoricalGameLeague.BaaNba, 10, new(2, Played(0))),
        new("players:3", id, HistoricalGameLeague.BaaNba, 10, new(3, new HistoricalAppearance.DidNotPlay())),
        new("players:4", id, HistoricalGameLeague.BaaNba, 20, new(4, Played(4)))
    ];

    private static HistoricalAppearance Played(int points) => new HistoricalAppearance.Played(
        HistoricalField<int>.Recorded(points), HistoricalField<decimal>.Recorded(0), HistoricalField<decimal>.Unrecorded);
}
