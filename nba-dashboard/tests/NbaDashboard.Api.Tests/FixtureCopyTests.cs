using NbaDashboard.Core.Editorial;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class FixtureCopyTests
{
    private static readonly DateTimeOffset Cutoff = new(2026, 12, 22, 14, 0, 0, TimeSpan.Zero);
    private static readonly PreviewFixture Game = new("0022600300", new(2026, 12, 22),
        Cutoff.AddHours(11.5), new(1, "Lakes", 12, 8), new(2, "Rivers", 9, 11),
        "schedule-v1", Cutoff, Scheduled: true, Verified: true);
    private static readonly PreviewMeeting Meeting = new(
        new("0022600200", new(2026, 12, 10), 2, 98, 1, 101, "final-v1"), Cutoff, Verified: true);

    [Fact]
    public void Includes_proof_at_cutoff_and_drops_later_corrections()
    {
        var draft = FixtureCopy.Draft(Game, Cutoff, Meeting)!;
        Assert.Equal("Lakes beat Rivers 101–98 on December 10, 2026. They meet again on December 22 at 7:30 PM CT.", draft.Text);
        Assert.Equal(Meeting, draft.Meeting);
        var fallback = FixtureCopy.Draft(Game, Cutoff);
        Assert.Equal("Lakes (12–8) face Rivers (9–11). Tipoff is December 22 at 7:30 PM CT.", fallback!.Text);
        Assert.Equal(fallback, FixtureCopy.Draft(Game, Cutoff, Meeting with {
            AvailableAt = Cutoff.AddTicks(1), Result = Meeting.Result with { Points = 120 } }));
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(3)]
    public void Suppresses_verified_fixtures_months_from_tipoff(int months)
    {
        var game = Game with { ProviderDate = Game.ProviderDate.AddMonths(months) };
        Assert.Null(FixtureCopy.Draft(game, Cutoff, Meeting));
        Assert.Null(FixtureCopy.Draft(game, Cutoff));
    }

    [Fact]
    public void Allows_provider_day_ahead_of_Chicago_and_UTC()
    {
        var game = Game with { Tipoff = Cutoff.AddHours(8), ProviderDate = Game.ProviderDate.AddDays(1) };
        var draft = FixtureCopy.Draft(game, Cutoff, Meeting with { Verified = false });
        Assert.Equal("Lakes (12–8) face Rivers (9–11). Tipoff is December 22 at 4:00 PM CT.", draft!.Text);
        Assert.Null(draft.Meeting);
    }

    [Fact]
    public void Unsupported_evidence_leaves_no_trace_in_the_preview()
    {
        var fallback = FixtureCopy.Draft(Game, Cutoff);
        var row = Meeting.Result;
        foreach (var unsupported in new[] {
            Meeting with { Verified = false }, Meeting with { AvailableAt = null },
            Meeting with { AvailableAt = Cutoff.AddDays(-15) },
            Meeting with { Result = row with { GameId = Game.GameId } },
            Meeting with { Result = row with { GameId = "0022500001" } },
            Meeting with { Result = row with { Date = Game.ProviderDate } },
            Meeting with { Result = row with { OpponentId = 3 } },
            Meeting with { Result = row with { Points = 101 } },
            Meeting with { Result = row with { SourceRow = "" } } })
            Assert.Equal(fallback, FixtureCopy.Draft(Game, Cutoff, unsupported));
    }

    [Fact]
    public void Suppresses_unsupported_or_started_fixtures_even_with_a_meeting()
    {
        foreach (var unsupported in new[] {
            Game with { Scheduled = false }, Game with { Verified = false },
            Game with { AvailableAt = null }, Game with { AvailableAt = Cutoff.AddTicks(1) },
            Game with { Tipoff = null }, Game with { Tipoff = Cutoff },
            Game with { Tipoff = Game.Tipoff?.AddDays(1) },
            Game with { GameId = "0042600300" }, Game with { Home = Game.Away },
            Game with { Away = Game.Away with { Wins = -1 } } })
            Assert.Null(FixtureCopy.Draft(unsupported, Cutoff, Meeting));
    }

    [Fact]
    public void Suppresses_conflicting_records_only_when_the_result_is_known()
    {
        var noWins = Game with { Away = Game.Away with { Wins = 0 } };
        var unbeaten = Game with { Home = Game.Home with { Losses = 0 } };
        Assert.Null(FixtureCopy.Draft(noWins, Cutoff, Meeting));
        Assert.Null(FixtureCopy.Draft(unbeaten, Cutoff, Meeting));
        var reversed = Game with { Away = unbeaten.Home, Home = unbeaten.Away };
        Assert.Null(FixtureCopy.Draft(reversed, Cutoff, Meeting));
        Assert.NotNull(FixtureCopy.Draft(noWins, Cutoff, Meeting with { AvailableAt = Cutoff.AddTicks(1) }));
    }
}
