namespace NbaDashboard.Infrastructure.History;

public enum HistoricalIdentityKind { Team, Player }

// SourceVersion identifies a specific snapshot within its source namespace.
public sealed record HistoricalIdentityKey(string SourceVersion, HistoricalStageScope Scope,
    HistoricalIdentityKind Kind, int SourceId);

// A null CanonicalId records an unresolved decision. Evidence identifies the
// supporting source records; Reason records why they confirm or fail to resolve the identity.
public sealed record HistoricalIdentityDecision(HistoricalIdentityKey Key, int? CanonicalId,
    string Evidence, string Reason);

public sealed record HistoricalIdentityLookup(HistoricalIdentityKey Key,
    IReadOnlyList<HistoricalIdentityDecision> Decisions);

public sealed record HistoricalIdentityReplay(HistoricalStageGame OriginalGame,
    IReadOnlyList<HistoricalStageAppearance> OriginalAppearances, IReadOnlyList<HistoricalIdentityLookup> Lookups);

internal sealed class HistoricalIdentityResolver(IEnumerable<HistoricalIdentityDecision> decisions)
{
    private readonly ILookup<HistoricalIdentityKey, HistoricalIdentityDecision> _decisions =
        decisions.ToLookup(decision => decision.Key);

    public (HistoricalStageGame Game, IReadOnlyList<HistoricalStageAppearance> Appearances,
        HistoricalIdentityReplay Replay, bool Resolved) Resolve(HistoricalStageGame game,
        IReadOnlyList<HistoricalStageAppearance> appearances)
    {
        var lookups = new Dictionary<HistoricalIdentityKey, HistoricalIdentityLookup>();
        var resolved = true;

        int Canonical(string? version, HistoricalIdentityKind kind, int sourceId)
        {
            if (version is null)
                return sourceId;

            var key = new HistoricalIdentityKey(version, game.Scope, kind, sourceId);
            if (!lookups.TryGetValue(key, out var lookup))
            {
                lookup = new(key, Array.AsReadOnly(_decisions[key].ToArray()));
                lookups.Add(key, lookup);
            }

            if (sourceId > 0 && !string.IsNullOrWhiteSpace(version) && lookup.Decisions.Count == 1)
            {
                var decision = lookup.Decisions[0];
                if (decision.CanonicalId is > 0 &&
                    !string.IsNullOrWhiteSpace(decision.Evidence) && !string.IsNullOrWhiteSpace(decision.Reason))
                    return decision.CanonicalId.Value;
            }

            resolved = false;
            return sourceId;
        }

        var canonicalGame = game with
        {
            Home = game.Home with { TeamId = Canonical(game.IdentitySourceVersion, HistoricalIdentityKind.Team, game.Home.TeamId) },
            Away = game.Away with { TeamId = Canonical(game.IdentitySourceVersion, HistoricalIdentityKind.Team, game.Away.TeamId) },
            IdentitySourceVersion = null
        };
        var canonicalAppearances = appearances.Select(row => row with
        {
            TeamId = Canonical(row.IdentitySourceVersion, HistoricalIdentityKind.Team, row.TeamId),
            Player = row.Player with
            {
                PlayerId = Canonical(row.IdentitySourceVersion, HistoricalIdentityKind.Player, row.Player.PlayerId)
            },
            IdentitySourceVersion = null
        }).ToArray();

        return (canonicalGame, Array.AsReadOnly(canonicalAppearances),
            new(game, appearances, Array.AsReadOnly(lookups.Values.ToArray())), resolved);
    }
}
