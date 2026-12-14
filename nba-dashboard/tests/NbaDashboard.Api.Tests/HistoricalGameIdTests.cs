using NbaDashboard.Core.Editorial;
using Xunit;

namespace NbaDashboard.Api.Tests;

public class HistoricalGameIdTests
{
    [Fact]
    public void ImportRowsJoinByCanonicalId()
    {
        var games = new[] { "0024600123", "0044600123" };
        var teamRows = new[] { "24600123", "44600123" };
        var gamesById = games.ToDictionary(NormalizeBaaNba);

        Assert.Equal(games, teamRows.Select(raw => gamesById[NormalizeBaaNba(raw)]));
    }

    [Theory]
    [InlineData("0012500123")]
    [InlineData("0022500123")]
    [InlineData("0032500123")]
    [InlineData("0042500123")]
    [InlineData("0052500123")]
    [InlineData("0062500123")]
    public void PreservesAuditedPrefixesAndLeadingZeros(string canonical)
    {
        Assert.Equal(canonical, NormalizeBaaNba(canonical));
        Assert.Equal(canonical, NormalizeBaaNba(canonical[2..]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0000000000")]
    [InlineData("022500123")]
    [InlineData("2250123")]
    [InlineData("00022500123")]
    [InlineData("0072500123")]
    [InlineData("0172500123")]
    [InlineData("22500123 ")]
    [InlineData("22500123.0")]
    [InlineData("2.2500123e7")]
    [InlineData("+22500123")]
    [InlineData("194611010ABC")]
    [InlineData("002250012٣")]
    public void RejectsMalformedOrUnsupportedRepresentations(string? rawId)
    {
        Assert.False(HistoricalGameId.TryNormalize(HistoricalGameLeague.BaaNba, rawId, out var id));
        Assert.Null(id);
    }

    [Theory]
    [InlineData(HistoricalGameLeague.Aba, "0024600123")]
    [InlineData(HistoricalGameLeague.Aba, "24600123")]
    [InlineData(HistoricalGameLeague.Unknown, "0024600123")]
    public void RejectsRowsOutsideBaaNbaLeague(HistoricalGameLeague league, string rawId)
    {
        Assert.False(HistoricalGameId.TryNormalize(league, rawId, out var id));
        Assert.Null(id);
    }

    private static string NormalizeBaaNba(string rawId)
    {
        Assert.True(HistoricalGameId.TryNormalize(HistoricalGameLeague.BaaNba, rawId, out var id));
        return id!;
    }
}
