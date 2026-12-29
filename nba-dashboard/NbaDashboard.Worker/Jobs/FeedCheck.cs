using System.Globalization;
using System.Text.Json;
using NbaDashboard.Infrastructure.NbaStats;

namespace NbaDashboard.Worker.Jobs;

/// <summary>Prints one raw scoreboard and one raw game summary next to what the site would read from them.</summary>
public static class FeedCheck
{
    public static async Task<int> Run(NbaStatsClient nba, string date, string gameId, TextWriter output)
    {
        if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            || gameId.Length != 10 || !gameId.All(char.IsAsciiDigit))
        {
            await output.WriteLineAsync("Usage: feed-check YYYY-MM-DD GAME_ID");
            return 64;
        }
        var board = await nba.GetAsync<JsonElement?>("scoreboardv3", new() { ["GameDate"] = date, ["LeagueID"] = "00" });
        var summary = await nba.GetAsync<JsonElement?>("boxscoresummaryv3", new() { ["GameID"] = gameId });
        var slate = ProviderFeed.ReadScoreboard(board, day);
        var game = ProviderFeed.ReadSummary(summary, gameId);
        var pretty = new JsonSerializerOptions { WriteIndented = true };
        await output.WriteLineAsync($"RAW scoreboardv3\n{JsonSerializer.Serialize(board, pretty)}\n\nRAW boxscoresummaryv3\n{JsonSerializer.Serialize(summary, pretty)}");
        await output.WriteLineAsync($"\nREAD scoreboardv3\n{(slate == null ? "NOT READABLE" : JsonSerializer.Serialize(slate, pretty))}");
        await output.WriteLineAsync($"\nREAD boxscoresummaryv3\n{(game == null ? "NOT READABLE" : JsonSerializer.Serialize(game, pretty))}");
        return slate is { AllRead: true } && game != null ? 0 : 2;
    }
}
