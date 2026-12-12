using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using NbaDashboard.Core.Editorial;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Worker.Desk;

// Offline only. A reconstructed example never passes through the publication store.
public static class DailyExample
{
    private static readonly DailyRules Rules = new("fixture-1", "morning-paper-1", "game-1", "headline-1", 0);

    private static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, EditionStore.Json)));

    // A whole source version, including its own scoreboard and historical player names.
    // Fixture availability equals retrieval. Local database write times are unrelated.
    public sealed record Snapshot(DateOnly ProviderDate, DateTimeOffset RetrievedAt, FinalScore[] Scores, Game[] Games);

    public static DailyRevision Build(DateOnly edition, bool incomplete)
    {
        var (scores, games) = DeskDemo.Fixture(edition, incomplete);
        var retrieved = games.Select(g => g.IngestedAt).Distinct().Single();
        return Replay(edition, [new Snapshot(edition.AddDays(-1), retrieved, scores, games)]);
    }

    public static DailyRevision Replay(DateOnly edition, IEnumerable<Snapshot> history)
    {
        var day = edition.AddDays(-1);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
        var cutoff = TimeZoneInfo.ConvertTimeToUtc(edition.ToDateTime(new TimeOnly(7, 0)), zone);
        var eligible = history.Where(x => x.ProviderDate == day && x.RetrievedAt <= cutoff)
            .OrderByDescending(x => x.RetrievedAt).Take(2).ToArray();
        if (eligible.Length == 0 || (eligible.Length == 2 && eligible[0].RetrievedAt == eligible[1].RetrievedAt))
            throw new InvalidDataException("No unambiguous fixture snapshot at the issue cutoff.");

        var retrieved = eligible[0].RetrievedAt.ToUniversalTime();
        var scores = eligible[0].Scores.OrderBy(s => s.Id, StringComparer.Ordinal).ToArray();
        var games = eligible[0].Games.OrderBy(g => g.Id, StringComparer.Ordinal).ToArray();
        if (scores.Length == 0 || scores.DistinctBy(s => s.Id).Count() != scores.Length ||
            !scores.Select(s => s.Id).SequenceEqual(games.Select(g => g.Id)))
            throw new InvalidDataException("Fixture scoreboard and games disagree.");

        var snapshot = Hash(new
        {
            day, retrieved, scores,
            boxes = games.Select(g => new
            {
                g.Id, home = g.HomeTeam.Abbreviation, away = g.VisitorTeam.Abbreviation,
                players = g.PlayerGameStats.OrderBy(p => p.PlayerId).Select(p => new
                {
                    p.TeamId, p.PlayerId, p.Player.FirstName, p.Player.LastName,
                    // SQLite returns 48.0 for the fixture's 48. Keep the original v1 hash.
                    Minutes = decimal.IsInteger(p.Minutes) ? decimal.Truncate(p.Minutes) : p.Minutes,
                    p.Points
                }),
                advanced = g.PlayerGameAdvanced.OrderBy(p => p.PlayerId).Select(p => new { p.TeamId, p.PlayerId })
            })
        });
        var source = new DailySource(snapshot, "DeskDemo", "1", "synthetic", retrieved, retrieved);
        var results = scores.Select(score =>
        {
            var g = games.Single(g => g.Id == score.Id);
            if (!MorningPaper.IsConfirmedFinal(day, score, g))
                throw new InvalidDataException("Fixture score is not confirmed.");
            return new VerifiedResult(g.Id, snapshot, "verified", score.HomeId, g.HomeTeam.Abbreviation,
                score.Home, score.AwayId, g.VisitorTeam.Abbreviation, score.Away);
        }).ToArray();
        var gaps = games.SelectMany(g => g.PlayerGameStats
            .Where(p => !g.PlayerGameAdvanced.Any(a => a.TeamId == p.TeamId && a.PlayerId == p.PlayerId))
            .OrderBy(p => p.PlayerId)
            .Select(p => new CoverageGap(g.Id, p.TeamId, p.PlayerId, "unknown"))).ToArray();
        var players = games.Sum(g => g.PlayerGameStats.Count);
        FieldCoverage[] coverage =
        [
            new("finalScore", scores.Length, results.Length, day, []),
            new("playerPoints", players, players, day, []),
            new("advancedRow", players, players - gaps.Length, gaps.Length == 0 ? day : null, gaps)
        ];

        var previous = CultureInfo.CurrentCulture;
        Shortlist list;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            list = MorningPaper.Select(edition, scores, games);
        }
        finally { CultureInfo.CurrentCulture = previous; }

        var limited = gaps.Length != 0;
        if (limited != (list.Blocker != null) || limited != (list.Stories.Length == 0))
            throw new InvalidDataException("Unexpected fixture selection.");
        var season = day.Month >= 10 ? day.Year : day.Year - 1;
        var id = FormattableString.Invariant($"demo:nba:regular:{edition:yyyy-MM-dd}");
        var stories = list.Stories.Select(s => ProjectStory(day, results.Single(r => r.GameId == s.GameId),
            games.Single(g => g.Id == s.GameId), s)).ToArray();
        var revision = Hash(new { id, cutoff, source, Rules, coverage, results, stories });
        return new DailyRevision(1, id, 1, revision, null, true, "reconstructed", limited ? "limited" : "complete",
            limited ? "An advanced player row is missing. Only verified final scores are shown." : null,
            null, "NBA", "regularSeason", season.ToString("D4", CultureInfo.InvariantCulture),
            day, edition, zone.Id, cutoff, source, Rules, coverage, results, stories);
    }

    private static DailyStory ProjectStory(DateOnly day, VerifiedResult result, Game game, Story story)
    {
        var team = story.PlayerId.HasValue
            ? game.PlayerGameStats.Single(p => p.PlayerId == story.PlayerId).TeamId
            : result.HomePoints > result.AwayPoints ? result.HomeTeamId : result.AwayTeamId;
        var evidence = new GameEvidence(result.SnapshotId, result.GameId, team,
            team == result.HomeTeamId ? result.HomePoints : result.AwayPoints, story.PlayerId, story.Points, story.Teammates);
        var subject = story.PlayerId is int player
            ? FormattableString.Invariant($"player-{player}") : FormattableString.Invariant($"team-{team}");
        var id = FormattableString.Invariant($"demo:nba:regular:{day:yyyy-MM-dd}:{story.GameId}:{subject}:{story.Angle}");
        var value = story.Points ?? Math.Abs(result.HomePoints - result.AwayPoints);
        var proof = Hash(new { id, value, evidence, Rules.Claims });
        var claim = new DailyClaim(id + ":claim", story.Angle, value, "points", "verified", proof, evidence);
        return new DailyStory(id, Hash(new { proof, story.Headline, Rules.Rendering }), story.Headline, claim);
    }
}
