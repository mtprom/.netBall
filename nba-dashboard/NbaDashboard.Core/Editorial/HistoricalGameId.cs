using System.Diagnostics.CodeAnalysis;

namespace NbaDashboard.Core.Editorial;

public enum HistoricalGameLeague
{
    Unknown,
    BaaNba,
    Aba
}

public static class HistoricalGameId
{
    // Applies to historical rows using the audited NBA provider ID format.
    public static bool TryNormalize(
        HistoricalGameLeague league,
        string? rawId,
        [NotNullWhen(true)] out string? canonicalId)
    {
        canonicalId = null;
        if (league != HistoricalGameLeague.BaaNba || rawId is null)
            return false;

        // The audited CSV form drops both leading zeros. A partial ID is unsupported.
        var candidate = rawId.Length == 8 ? "00" + rawId : rawId;
        if (candidate.Length != 10 || candidate[0] != '0' || candidate[1] != '0' ||
            candidate[2] is < '1' or > '6')
            return false;

        foreach (var digit in candidate)
        {
            if (digit is < '0' or > '9')
                return false;
        }

        canonicalId = candidate;
        return true;
    }
}
