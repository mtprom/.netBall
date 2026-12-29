using System.Text.Json;
using NbaDashboard.Core.Entities;

namespace NbaDashboard.Infrastructure.NbaStats;

/// <summary>
/// What a box score leaves out of a finished game: points by period and whether the court was neutral.
/// Kept in SyncStates, one row per game, so this needs no database migration.
/// </summary>
public sealed record StoredGameFacts(IReadOnlyList<int> Home, IReadOnlyList<int> Visitor, bool? NeutralSite)
{
    public static readonly StoredGameFacts None = new([], [], null);
    public static string Key(string gameId) => $"game_facts_{gameId}";

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>Periods come back only if they still match the stored score, which can be corrected later.</summary>
    public static StoredGameFacts Read(SyncState? row, int homeScore, int visitorScore)
    {
        if (row == null) return None;
        try
        {
            var facts = JsonSerializer.Deserialize<StoredGameFacts>(row.Value);
            if (facts is not { Home: not null, Visitor: not null }) return None;
            return ProviderFeed.AddUp(facts.Home, facts.Visitor, homeScore, visitorScore, over: true) ? facts : None with { NeutralSite = facts.NeutralSite };
        }
        catch (JsonException)
        {
            return None;
        }
    }
}
