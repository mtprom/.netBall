using NbaDashboard.Core.Editorial;
using static NbaDashboard.Core.Editorial.HistoricalAppearance;

namespace NbaDashboard.Api.Tests;

public class HistoricalPointsReconciliationTests
{
    [Theory]
    [InlineData(7, HistoricalPointsStatus.Verified)]
    [InlineData(8, HistoricalPointsStatus.ConflictingTotals)]
    public void ComparesCompletePointsToIndependentScore(int teamPoints, HistoricalPointsStatus status)
    {
        var result = HistoricalPointsReconciliation.Reconcile(teamPoints, [1, 2],
            [Row(1, 7), Row(2, 0), new(3, new DidNotPlay())]);

        Assert.Equal(new HistoricalPointsReconciliation(teamPoints, 7, status), result);
    }

    [Fact]
    public void CompleteRecordedZeroCanBeVerified()
    {
        Assert.Equal(new HistoricalPointsReconciliation(0, 0, HistoricalPointsStatus.Verified),
            HistoricalPointsReconciliation.Reconcile(0, [1], [Row(1, 0)]));
    }

    [Fact]
    public void MatchingPointsCannotHideMissingOrSubstitutedPlayers()
    {
        AssertIncomplete(7, [1, 2], [Row(1, 7)]);
        AssertIncomplete(7, [1, 2], [Row(1, 7), Row(3, 0)]);
        AssertIncomplete(7, [1], [Row(1, 7), Row(2, 0)]);
        AssertIncomplete(7, [1, 2], [Row(1, 7), new(2, new DidNotPlay())]);
    }

    [Fact]
    public void DuplicateIdentitiesCannotProveCompleteness()
    {
        AssertIncomplete(7, [1, 1], [Row(1, 7)]);
        AssertIncomplete(7, [1], [Row(1, 7), Row(1, 0)]);
        AssertIncomplete(7, [1], [Row(1, 7), new(1, new DidNotPlay())]);
    }

    [Fact]
    public void UnavailableOrInvalidPointsCannotSupplyAZero()
    {
        AssertIncomplete(7, [1, 2], [Row(1, 7), Row(2, HistoricalField<int>.Unknown)]);
        AssertIncomplete(7, [1, 2], [Row(1, 7), Row(2, HistoricalField<int>.Unrecorded)]);
        AssertIncomplete(7, [1, 2, 3], [Row(1, 7), Row(2, -1), Row(3, 1)]);
    }

    [Fact]
    public void EmptyAndDnpOnlyEvidenceCannotVerifyAZeroScore()
    {
        AssertIncomplete(0, [], []);
        AssertIncomplete(0, [1], []);
        AssertIncomplete(0, [], [new(1, new DidNotPlay())]);
        AssertIncomplete(0, [1], [new(1, new DidNotPlay())]);
    }

    private static void AssertIncomplete(int teamPoints, int[] expected, HistoricalPlayerAppearance[] rows)
    {
        Assert.Equal(new HistoricalPointsReconciliation(teamPoints, null, HistoricalPointsStatus.IncompleteEvidence),
            HistoricalPointsReconciliation.Reconcile(teamPoints, expected, rows));
    }

    private static HistoricalPlayerAppearance Row(int id, int points) =>
        Row(id, HistoricalField<int>.Recorded(points));

    private static HistoricalPlayerAppearance Row(int id, HistoricalField<int> points) =>
        new(id, new Played(points, HistoricalField<decimal>.Recorded(0), HistoricalField<decimal>.Unrecorded));
}
