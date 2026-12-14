using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public enum HistoricalCompetition { Unknown, RegularSeason, Playoffs, PlayIn, Exhibition, CupFinal }

public sealed record HistoricalStageScope(
    HistoricalGameLeague League, HistoricalCompetition Competition, int SeasonStartYear);

// Expected playing IDs are independently supplied canonical identities.
public sealed record HistoricalStageTeam(int TeamId, int Points, IReadOnlyList<int> ExpectedPlayingPlayerIds);

// A row with an identity source version carries raw IDs that require explicit resolution.
public sealed record HistoricalStageGame(string SourceRow, string? RawGameId, HistoricalStageScope Scope,
    DateOnly? ProviderDate, HistoricalStageTeam Home, HistoricalStageTeam Away, string? IdentitySourceVersion = null,
    bool SourceRosterOnly = false);

public sealed record HistoricalStageAppearance(string SourceRow, string? RawGameId, HistoricalGameLeague League,
    int TeamId, HistoricalPlayerAppearance Player, string? IdentitySourceVersion = null);

public sealed record HistoricalStageWindow(int SeasonStartYear, HistoricalSeasonWindow Dates);

public enum HistoricalStageRejectionReason
{
    UnsupportedGameId, OrphanAppearance, DuplicateGame, CompetitionMismatch, SeasonRejected,
    InvalidTeams, AppearanceForUnexpectedTeam, DuplicatePlayer, PointsRejected, IdentityUnresolved
}

public sealed record HistoricalStageRejection(HistoricalStageRejectionReason Reason, string? CanonicalGameId,
    IReadOnlyList<HistoricalStageGame> Games, IReadOnlyList<HistoricalStageAppearance> Appearances,
    HistoricalStageWindow? Window = null, HistoricalGameSeasonStatus? SeasonStatus = null,
    HistoricalPointsReconciliation? HomePoints = null, HistoricalPointsReconciliation? AwayPoints = null,
    HistoricalIdentityReplay? IdentityReplay = null);

public sealed record HistoricalStagedGame(string CanonicalGameId, HistoricalStageGame Game,
    IReadOnlyList<HistoricalStageAppearance> Appearances, HistoricalIdentityReplay? IdentityReplay = null);

public sealed record HistoricalStageResult(IReadOnlyList<HistoricalStagedGame> Accepted,
    IReadOnlyList<HistoricalStageRejection> Rejected);

// In-memory validation over adapter-supplied rows. SourceRow identifies the raw
// record. SourceRosterOnly requires empty expected rosters and preserves the
// distinction between an independent team score and an independent roster.
public static class HistoricalStaging
{
    public static HistoricalStageResult Stage(IEnumerable<HistoricalStageGame> games,
        IEnumerable<HistoricalStageAppearance> appearances,
        IReadOnlyDictionary<int, HistoricalStageWindow> windowsByStartYear,
        IEnumerable<HistoricalIdentityDecision>? identityDecisions = null)
    {
        var resolver = new HistoricalIdentityResolver(identityDecisions ?? []);
        var accepted = new List<HistoricalStagedGame>();
        var rejected = new List<HistoricalStageRejection>();
        var gamesById = new Dictionary<string, List<HistoricalStageGame>>();
        var appearancesById = new Dictionary<string, List<HistoricalStageAppearance>>();
        foreach (var row in games)
        {
            var game = row with { Home = Snapshot(row.Home), Away = Snapshot(row.Away) };
            if (HistoricalGameId.TryNormalize(game.Scope.League, game.RawGameId, out var id))
                AddRow(gamesById, id, game);
            else
                rejected.Add(new(HistoricalStageRejectionReason.UnsupportedGameId, null, [game], []));
        }

        foreach (var row in appearances)
        {
            if (!HistoricalGameId.TryNormalize(row.League, row.RawGameId, out var id))
                rejected.Add(new(HistoricalStageRejectionReason.UnsupportedGameId, null, [], [row]));
            else
                AddRow(appearancesById, id, row);
        }

        foreach (var (id, batch) in gamesById)
        {
            IReadOnlyList<HistoricalStageAppearance> rows = appearancesById.Remove(id, out var matches)
                ? matches.AsReadOnly()
                : [];
            if (batch.Count != 1)
            {
                rejected.Add(new(HistoricalStageRejectionReason.DuplicateGame, id, batch.AsReadOnly(), rows));
                continue;
            }

            var game = batch[0];
            var validationGame = game;
            var validationRows = rows;
            HistoricalIdentityReplay? replay = null;
            if (game.IdentitySourceVersion is not null || rows.Any(row => row.IdentitySourceVersion is not null))
            {
                (validationGame, validationRows, replay, var resolved) = resolver.Resolve(game, rows);
                if (!resolved)
                {
                    windowsByStartYear.TryGetValue(game.Scope.SeasonStartYear, out var window);
                    rejected.Add(new(HistoricalStageRejectionReason.IdentityUnresolved, id, [game], rows,
                        window, IdentityReplay: replay));
                    continue;
                }
            }

            var rejection = Validate(id, validationGame, validationRows, windowsByStartYear);
            if (rejection is null)
                accepted.Add(new(id, validationGame, validationRows, replay));
            else
                rejected.Add(rejection with { Games = [game], Appearances = rows, IdentityReplay = replay });
        }

        foreach (var (id, rows) in appearancesById)
            rejected.Add(new(HistoricalStageRejectionReason.OrphanAppearance, id, [], rows.AsReadOnly()));

        return new(accepted.AsReadOnly(), rejected.AsReadOnly());
    }

    private static HistoricalStageRejection? Validate(string id, HistoricalStageGame game,
        IReadOnlyList<HistoricalStageAppearance> rows, IReadOnlyDictionary<int, HistoricalStageWindow> windows)
    {
        if (game.Scope.Competition != CompetitionOf(id))
            return new(HistoricalStageRejectionReason.CompetitionMismatch, id, [game], rows);

        var season = game.Scope.SeasonStartYear;
        windows.TryGetValue(season, out var window);
        var seasonStatus = ValidateSeason(game, season, window);
        if (seasonStatus != HistoricalGameSeasonStatus.Assigned)
            return new(HistoricalStageRejectionReason.SeasonRejected, id, [game], rows, window, seasonStatus);

        if (game.Home.TeamId <= 0 || game.Away.TeamId <= 0 || game.Home.TeamId == game.Away.TeamId ||
            game.Home.Points < 0 || game.Away.Points < 0 || game.Home.Points == game.Away.Points)
            return new(HistoricalStageRejectionReason.InvalidTeams, id, [game], rows, window);

        var homeRows = new List<HistoricalPlayerAppearance>();
        var awayRows = new List<HistoricalPlayerAppearance>();
        var seen = new HashSet<int>();
        foreach (var row in rows)
        {
            if (row.TeamId == game.Home.TeamId)
                homeRows.Add(row.Player);
            else if (row.TeamId == game.Away.TeamId)
                awayRows.Add(row.Player);
            else
                return new(HistoricalStageRejectionReason.AppearanceForUnexpectedTeam, id, [game], rows, window);

            if (!seen.Add(row.Player.PlayerId))
                return new(HistoricalStageRejectionReason.DuplicatePlayer, id, [game], rows, window);
        }

        HistoricalPointsReconciliation CheckTeam(HistoricalStageTeam team, List<HistoricalPlayerAppearance> players) =>
            game.SourceRosterOnly && team.ExpectedPlayingPlayerIds.Count == 0
                ? HistoricalPointsReconciliation.CompareSourceSum(team.Points, players)
                : HistoricalPointsReconciliation.Reconcile(team.Points, team.ExpectedPlayingPlayerIds, players);

        var home = CheckTeam(game.Home, homeRows);
        var away = CheckTeam(game.Away, awayRows);
        var required = game.SourceRosterOnly ? HistoricalPointsStatus.SourceSumMatches : HistoricalPointsStatus.Verified;
        return home.Status == required && away.Status == required
            ? null
            : new(HistoricalStageRejectionReason.PointsRejected, id, [game], rows, window, HomePoints: home, AwayPoints: away);
    }

    private static HistoricalGameSeasonStatus ValidateSeason(HistoricalStageGame game, int season,
        HistoricalStageWindow? window)
    {
        if (window is null)
            return HistoricalGameSeasonStatus.MissingSeasonWindow;

        // A full provider season starts within its declared calendar year and
        // can extend through the following year (including the 2020 bubble).
        if (window.SeasonStartYear != season || window.Dates.FirstDate.Year != season ||
            window.Dates.LastDate.Year > season + 1)
            return HistoricalGameSeasonStatus.InvalidSeasonWindow;

        return HistoricalGameSeason.Assign(game.Scope.League, game.RawGameId, game.ProviderDate,
            new Dictionary<int, HistoricalSeasonWindow> { [season] = window.Dates }, out _);
    }

    private static HistoricalCompetition CompetitionOf(string id) => id[2] switch
    {
        '2' => HistoricalCompetition.RegularSeason,
        '4' => HistoricalCompetition.Playoffs,
        '5' => HistoricalCompetition.PlayIn,
        '6' => HistoricalCompetition.CupFinal,
        _ => HistoricalCompetition.Exhibition // 001 preseason and 003 All-Star
    };

    private static HistoricalStageTeam Snapshot(HistoricalStageTeam team) =>
        team with { ExpectedPlayingPlayerIds = Array.AsReadOnly(team.ExpectedPlayingPlayerIds.ToArray()) };

    private static void AddRow<T>(Dictionary<string, List<T>> batches, string id, T row)
    {
        if (!batches.TryGetValue(id, out var batch))
        {
            batch = [];
            batches.Add(id, batch);
        }
        batch.Add(row);
    }
}
