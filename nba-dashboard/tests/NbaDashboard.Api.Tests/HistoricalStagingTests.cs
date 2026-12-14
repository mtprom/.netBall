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

    [Fact]
    public void ConfirmedAndAmbiguousIdentitiesReplayFromRetainedEvidence()
    {
        const string version = "synthetic-box-v1";
        const string confirmedId = "0022300001";
        const string ambiguousId = "0022300002";
        var confirmed = Game(confirmedId);
        var ambiguous = Game(ambiguousId) with { SourceRow = "games:2" };
        var confirmedRows = Rows(confirmedId);
        confirmedRows[0] = confirmedRows[0] with
        {
            TeamId = 901, Player = confirmedRows[0].Player with { PlayerId = 901 }, IdentitySourceVersion = version
        };
        var ambiguousRows = Rows(ambiguousId);
        ambiguousRows[2] = ambiguousRows[2] with
        {
            TeamId = 901, Player = ambiguousRows[2].Player with { PlayerId = 903 }, IdentitySourceVersion = version
        };
        HistoricalIdentityDecision[] decisions =
        [
            new(new(version, confirmed.Scope, HistoricalIdentityKind.Team, 901), 10, "team-crosswalk:1", "Home team confirmed"),
            new(new(version, confirmed.Scope, HistoricalIdentityKind.Player, 901), 1, "roster:1", "Player confirmed"),
            new(new(version, confirmed.Scope, HistoricalIdentityKind.Player, 903), null,
                "roster:3 and roster:4", "Two players share the source alias")
        ];
        var staged = Stage([confirmed, ambiguous], [.. confirmedRows, .. ambiguousRows], decisions);
        var accepted = Assert.Single(staged.Accepted);
        var rejected = Assert.Single(staged.Rejected);
        Assert.Equal(confirmedId, accepted.CanonicalGameId);
        Assert.Equal(ambiguousId, rejected.CanonicalGameId);
        Assert.Equal(HistoricalStageRejectionReason.IdentityUnresolved, rejected.Reason);
        Assert.Equal(10, accepted.Appearances[0].TeamId);
        Assert.Equal(1, accepted.Appearances[0].Player.PlayerId);
        Assert.Equal(confirmed.Home.ExpectedPlayingPlayerIds, accepted.Game.Home.ExpectedPlayingPlayerIds);
        var acceptedReplay = Assert.IsType<HistoricalIdentityReplay>(accepted.IdentityReplay);
        var rejectedReplay = Assert.IsType<HistoricalIdentityReplay>(rejected.IdentityReplay);
        Assert.Equal(confirmedRows, acceptedReplay.OriginalAppearances.ToArray());
        Assert.Equal(ambiguousRows, rejected.Appearances.ToArray());
        Assert.Equal(ambiguousRows, rejectedReplay.OriginalAppearances.ToArray());
        Assert.Contains(decisions[2], rejectedReplay.Lookups.SelectMany(lookup => lookup.Decisions));

        var replays = new[] { rejectedReplay, acceptedReplay };
        var rerun = Stage(replays.Select(replay => replay.OriginalGame),
            replays.SelectMany(replay => replay.OriginalAppearances),
            replays.SelectMany(replay => replay.Lookups).GroupBy(lookup => lookup.Key)
                .SelectMany(group => group.First().Decisions));
        var acceptedAgain = Assert.Single(rerun.Accepted);
        Assert.Equal(accepted.CanonicalGameId, acceptedAgain.CanonicalGameId);
        Assert.Equal(accepted.Appearances.ToArray(), acceptedAgain.Appearances.ToArray());
        var rejectedAgain = Assert.Single(rerun.Rejected);
        Assert.Equal(rejected.CanonicalGameId, rejectedAgain.CanonicalGameId);
        Assert.Equal(rejected.Reason, rejectedAgain.Reason);
        Assert.Equal(rejectedReplay.Lookups.SelectMany(lookup => lookup.Decisions).ToArray(),
            rejectedAgain.IdentityReplay!.Lookups.SelectMany(lookup => lookup.Decisions).ToArray());

        var date = confirmed.ProviderDate!.Value;
        var coverage = HistoricalCoverageLedger.Measure(
            new(confirmed.Scope, new(date, date), HistoricalCoverageField.Points),
            new("independent-scores-v1", [new(confirmedId, date), new(ambiguousId, date)],
                [new(confirmedId, 10, 1), new(confirmedId, 10, 2), new(confirmedId, 20, 4),
                 new(ambiguousId, 10, 1), new(ambiguousId, 10, 2), new(ambiguousId, 20, 4)]),
            rerun, version);
        Assert.Null(coverage.ContinuousVerifiedStart);
        Assert.Equal(ambiguousId, Assert.Single(coverage.MissingGames).CanonicalGameId);
        Assert.Same(rejectedAgain, Assert.Single(coverage.Quarantines));
    }

    [Theory]
    [InlineData("version")]
    [InlineData("season")]
    [InlineData("competition")]
    [InlineData("league")]
    [InlineData("evidence")]
    [InlineData("duplicate")]
    [InlineData("identical")]
    [InlineData("placeholder")]
    public void RawGameTeamRequiresOneSupportedDecisionInScope(string mismatch)
    {
        const string id = "0022300001";
        var game = Game(id) with { IdentitySourceVersion = "version-a" };
        if (mismatch == "placeholder")
            game = game with { Home = game.Home with { TeamId = 0 } };
        var homeKey = new HistoricalIdentityKey("version-a", game.Scope, HistoricalIdentityKind.Team, game.Home.TeamId);
        var away = new HistoricalIdentityDecision(homeKey with { SourceId = 20 }, 20, "crosswalk:2", "Away confirmed");
        var home = new HistoricalIdentityDecision(homeKey, 10, "crosswalk:1", "Home confirmed");
        HistoricalIdentityDecision[] decisions = mismatch switch
        {
            "version" => [away, home with { Key = homeKey with { SourceVersion = "version-b" } }],
            "season" => [away, home with { Key = homeKey with { Scope = game.Scope with { SeasonStartYear = 2022 } } }],
            "competition" => [away, home with { Key = homeKey with { Scope = game.Scope with { Competition = HistoricalCompetition.Playoffs } } }],
            "league" => [away, home with { Key = homeKey with { Scope = game.Scope with { League = HistoricalGameLeague.Aba } } }],
            "evidence" => [away, home with { Evidence = "" }],
            "duplicate" => [away, home, home with { CanonicalId = 99 }],
            "identical" => [away, home, home],
            _ => [away, home]
        };
        var rejection = Assert.Single(Stage([game], Rows(id), decisions).Rejected);
        Assert.Equal(HistoricalStageRejectionReason.IdentityUnresolved, rejection.Reason);
        var replay = Assert.IsType<HistoricalIdentityReplay>(rejection.IdentityReplay);
        var lookup = Assert.Single(replay.Lookups, lookup => lookup.Key == homeKey);
        Assert.Equal(mismatch switch
        {
            "duplicate" or "identical" => 2,
            "evidence" or "placeholder" => 1,
            _ => 0
        }, lookup.Decisions.Count);
        var rerun = Stage([replay.OriginalGame], replay.OriginalAppearances,
            replay.Lookups.SelectMany(lookup => lookup.Decisions));
        Assert.Empty(rerun.Accepted);
        Assert.Equal(rejection.Reason, Assert.Single(rerun.Rejected).Reason);
    }

    [Fact]
    public void ConfirmedGameTeamMappingsStillRequireCanonicalPlayerReconciliation()
    {
        const string id = "0022300001";
        const string version = "scoreboard-v1";
        var game = Game(id) with { IdentitySourceVersion = version };
        game = game with { Home = game.Home with { TeamId = 910 }, Away = game.Away with { TeamId = 920 } };
        var key = new HistoricalIdentityKey(version, game.Scope, HistoricalIdentityKind.Team, 910);
        HistoricalIdentityDecision[] decisions =
        [
            new(key, 10, "crosswalk:1", "Home confirmed"),
            new(key with { SourceId = 920 }, 20, "crosswalk:2", "Away confirmed")
        ];
        var accepted = Assert.Single(Stage([game], Rows(id), decisions).Accepted);
        Assert.Equal(10, accepted.Game.Home.TeamId);
        Assert.Equal(20, accepted.Game.Away.TeamId);
        Assert.Equal(910, accepted.IdentityReplay!.OriginalGame.Home.TeamId);

        var rows = Rows(id);
        rows[1] = rows[1] with { Player = rows[1].Player with { PlayerId = 1 } };
        var rejected = Assert.Single(Stage([game], rows, decisions).Rejected);
        Assert.Equal(HistoricalStageRejectionReason.DuplicatePlayer, rejected.Reason);
        Assert.Equal(910, Assert.Single(rejected.Games).Home.TeamId);
        Assert.NotNull(rejected.IdentityReplay);
    }

    private static HistoricalStageResult Stage(IEnumerable<HistoricalStageGame> games,
        IEnumerable<HistoricalStageAppearance> rows, IEnumerable<HistoricalIdentityDecision>? decisions = null)
        => HistoricalStaging.Stage(games, rows,
        new Dictionary<int, HistoricalStageWindow>
        {
            [2023] = new(2023, new(new(2023, 10, 1), new(2024, 6, 30))),
            [1946] = new(1946, new(new(1946, 11, 1), new(1947, 4, 30)))
        }, decisions);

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
