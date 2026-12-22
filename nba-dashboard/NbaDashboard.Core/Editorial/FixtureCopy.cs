using System.Globalization;

namespace NbaDashboard.Core.Editorial;

public sealed record PreviewTeam(int Id, string Name, int Wins, int Losses)
{
    internal bool Supported => Id > 0 && Wins >= 0 && Losses >= 0 &&
        !string.IsNullOrWhiteSpace(Name) && Name.Trim() == Name && !Name.Any(char.IsControl);
}

// One verified NBA regular-season snapshot covers schedule, labels and both pregame records.
// The caller supplies the revision known at cutoff, never today's standings or a live status.
public sealed record PreviewFixture(string GameId, DateOnly ProviderDate, DateTimeOffset? Tipoff,
    PreviewTeam Away, PreviewTeam Home, string SnapshotId, DateTimeOffset? AvailableAt,
    bool Scheduled, bool Verified);

public sealed record PreviewMeeting(ScoringResult Result, DateTimeOffset? AvailableAt, bool Verified);

public sealed record FixtureCopy(PreviewFixture Fixture, DateTimeOffset Cutoff, PreviewMeeting? Meeting, string Text)
{
    public string Version => "fixture-copy:v1";
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    public static FixtureCopy? Draft(PreviewFixture game, DateTimeOffset cutoff, PreviewMeeting? meeting = null)
    {
        var away = game.Away;
        var home = game.Home;
        if (!game.Verified || !game.Scheduled || string.IsNullOrWhiteSpace(game.SnapshotId) ||
            game.AvailableAt is not { } known || known == default || known > cutoff ||
            game.Tipoff is not { } tip || tip <= cutoff || game.ProviderDate == default ||
            !RegularSeason(game.GameId) || !away.Supported || !home.Supported ||
            away.Id == home.Id || string.Equals(away.Name, home.Name, StringComparison.OrdinalIgnoreCase))
            return null;

        // The provider's basketball day can fall on either side of UTC midnight.
        var utcDay = DateOnly.FromDateTime(tip.UtcDateTime);
        if (Math.Abs(game.ProviderDate.DayNumber - utcDay.DayNumber) > 1)
            return null;

        var local = TimeZoneInfo.ConvertTime(tip, Chicago);
        if (local.Date != TimeZoneInfo.ConvertTime(cutoff, Chicago).Date)
            return null;

        var time = local.ToString("MMMM d 'at' h:mm tt", CultureInfo.InvariantCulture);
        if (meeting is { Verified: true, AvailableAt: { } available, Result: { } result } &&
            available != default && available <= cutoff && !string.IsNullOrWhiteSpace(result.SourceRow) &&
            RegularSeason(result.GameId) && result.GameId != game.GameId &&
            result.GameId[..5] == game.GameId[..5] && result.Date != default && result.Date < game.ProviderDate &&
            result.Date <= DateOnly.FromDateTime(available.UtcDateTime) &&
            result.Points >= 0 && result.OpponentPoints >= 0 && result.Points != result.OpponentPoints &&
            (result.TeamId == away.Id && result.OpponentId == home.Id ||
             result.TeamId == home.Id && result.OpponentId == away.Id))
        {
            var awayWon = result.Won == (result.TeamId == away.Id);
            var (winner, loser) = awayWon ? (away, home) : (home, away);
            // Neither source can resolve a direct contradiction in the season record.
            if (winner.Wins == 0 || loser.Losses == 0)
                return null;

            var score = $"{Math.Max(result.Points, result.OpponentPoints)}–{Math.Min(result.Points, result.OpponentPoints)}";
            var date = result.Date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture);
            return new(game, cutoff, meeting,
                $"{winner.Name} beat {loser.Name} {score} on {date}. They meet again on {time} CT.");
        }

        return new(game, cutoff, null,
            $"{away.Name} ({away.Wins}–{away.Losses}) face {home.Name} ({home.Wins}–{home.Losses}). Tipoff is {time} CT.");
    }

    private static bool RegularSeason(string id) =>
        HistoricalGameId.TryNormalize(HistoricalGameLeague.BaaNba, id, out var canonical) &&
        canonical == id && canonical[2] == '2';
}
