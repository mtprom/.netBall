using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using NbaDashboard.Infrastructure.History;
using Xunit;

namespace NbaDashboard.Api.Tests;

public sealed class HistoricalOfflineBatchTests : IDisposable
{
    private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "History", "synthetic-v1.json");
    private static string Checksum => File.ReadAllText(Path.ChangeExtension(Fixture, ".sha256")).Trim();
    private readonly string _directory = Directory.CreateTempSubdirectory("history-batch-").FullName;

    [Fact]
    public void TrainerRejectsInventoryEvenWhenAllExpectedPointsMatch()
    {
        var snapshot = JsonNode.Parse(File.ReadAllBytes(Fixture))!;
        // Keep the two clean games and remove the rejected third game.
        snapshot["games"]!.AsArray().RemoveAt(2);
        snapshot["appearances"]!.AsArray().RemoveAt(5);
        var request = snapshot["coverage"]![0]!;
        request["interval"]!["lastDate"] = "2023-12-02";
        var expected = request["expectations"]!;
        expected["games"]!.AsArray().RemoveAt(2);
        expected["playingAppearances"]!.AsArray().RemoveAt(5);
        expected["playingAppearances"]!.AsArray().RemoveAt(4);

        var editions = Replay();
        Assert.Equal(2, editions.Length);
        Assert.Single(editions[0].GameIds);
        Assert.Equal(1, editions[0].Coverage.ExpectedGames);
        Assert.Equal(2, editions[1].Coverage.ExpectedGames);
        expected["sourceInventoryOnly"] = true;
        Assert.Throws<InvalidDataException>(() => Replay());

        ScoringReplay[] Replay()
        {
            var path = Path.Combine(_directory, "trainer.json");
            File.WriteAllText(path, snapshot.ToJsonString());
            return HistoricalOfflineBatch.TrainerEditions(path, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
        }
    }

    [Fact]
    public void RerunReusesTheSameReportWithUniqueKeysAndStableEvidence()
    {
        var path = Path.Combine(_directory, "report.json");
        HistoricalOfflineBatch.Run(Fixture, Checksum, path);
        var first = File.ReadAllBytes(path);

        HistoricalOfflineBatch.Run(Fixture, Checksum, path);
        Assert.Equal(first, File.ReadAllBytes(path));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_directory)));

        using var report = JsonDocument.Parse(first);
        var root = report.RootElement;
        Assert.Equal(Checksum, root.GetProperty("snapshotSha256").GetString());
        Assert.Equal("synthetic-boxes:v1", root.GetProperty("sourceVersion").GetString());
        var accepted = root.GetProperty("accepted").EnumerateArray().ToArray();
        var gameKeys = accepted.Select(game => game.GetProperty("canonicalGameId").GetString()).ToArray();
        Assert.Equal(new[] { "0022300001", "0022300002" }, gameKeys);
        var appearances = accepted.SelectMany(game => game.GetProperty("appearances").EnumerateArray()
            .Select(row => (Game: game.GetProperty("canonicalGameId").GetString(),
                Team: row.GetProperty("teamId").GetInt32(),
                Player: row.GetProperty("player").GetProperty("playerId").GetInt32()))).ToArray();
        Assert.Equal(5, appearances.Length);
        Assert.Equal(appearances.Length, appearances.Distinct().Count());

        var rejection = Assert.Single(root.GetProperty("rejected").EnumerateArray());
        Assert.Equal("PointsRejected", rejection.GetProperty("reason").GetString());
        Assert.Equal("0022300003", rejection.GetProperty("canonicalGameId").GetString());
        Assert.Equal("boxes/3/101", Assert.Single(rejection.GetProperty("appearances").EnumerateArray())
            .GetProperty("sourceRow").GetString());

        var coverage = root.GetProperty("coverage").EnumerateArray()
            .ToDictionary(entry => entry.GetProperty("scope").GetProperty("field").GetString()!);
        Assert.Equal(3, coverage.Count);
        AssertCoverage(coverage["Points"], 4, 0, 0);
        AssertCoverage(coverage["Minutes"], 2, 2, 0);
        AssertCoverage(coverage["NetRating"], 0, 0, 4);
    }

    [Fact]
    public void ChangedSnapshotFailsChecksumBeforeWritingAReport()
    {
        var changed = Path.Combine(_directory, "changed.json");
        var report = Path.Combine(_directory, "report.json");
        File.WriteAllText(changed, File.ReadAllText(Fixture) + " ");

        var error = Assert.Throws<InvalidDataException>(() => HistoricalOfflineBatch.Run(changed, Checksum, report));
        Assert.Contains("SHA-256 mismatch", error.Message);
        Assert.False(File.Exists(report));
    }

    [Fact]
    public void ConflictingReportIsPreserved()
    {
        var path = Path.Combine(_directory, "report.json");
        File.WriteAllText(path, "prior report");

        Assert.Throws<InvalidDataException>(() => HistoricalOfflineBatch.Run(Fixture, Checksum, path));
        Assert.Equal("prior report", File.ReadAllText(path));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_directory)));
    }

    [Fact]
    public void ChecksummedSnapshotCannotOmitAnIndependentTeamTotal()
    {
        var snapshot = JsonNode.Parse(File.ReadAllText(Fixture))!;
        snapshot["games"]![0]!["away"]!.AsObject().Remove("points");
        var (path, checksum) = WriteSnapshot(snapshot);
        var report = Path.Combine(_directory, "report.json");

        Assert.Throws<JsonException>(() => HistoricalOfflineBatch.Run(path, checksum, report));
        Assert.False(File.Exists(report));
    }

    [Fact]
    public void DuplicateCoverageScopesAreRejectedBeforeWritingAReport()
    {
        var snapshot = JsonNode.Parse(File.ReadAllText(Fixture))!;
        var coverage = snapshot["coverage"]!.AsArray();
        coverage.Add(coverage[0]!.DeepClone());
        var (path, checksum) = WriteSnapshot(snapshot);
        var report = Path.Combine(_directory, "report.json");

        var error = Assert.Throws<InvalidDataException>(() => HistoricalOfflineBatch.Run(path, checksum, report));
        Assert.Contains("duplicate coverage", error.Message);
        Assert.False(File.Exists(report));
    }

    private (string Path, string Checksum) WriteSnapshot(JsonNode snapshot)
    {
        var path = Path.Combine(_directory, "modified.json");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(snapshot);
        File.WriteAllBytes(path, bytes);
        return (path, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private static void AssertCoverage(JsonElement entry, int recorded, int unknown, int unrecorded)
    {
        Assert.Equal("synthetic-schedule-and-lineups:v1", entry.GetProperty("expectedSourceVersion").GetString());
        Assert.Equal("synthetic-boxes:v1", entry.GetProperty("stagedSourceVersion").GetString());
        Assert.Equal(1, entry.GetProperty("didNotPlay").GetInt32());
        var missingGame = Assert.Single(entry.GetProperty("missingGames").EnumerateArray());
        Assert.Equal("0022300003", missingGame.GetProperty("canonicalGameId").GetString());
        Assert.Equal(2, entry.GetProperty("missingAppearances").GetArrayLength());
        Assert.Single(entry.GetProperty("quarantines").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("continuousVerifiedStart").ValueKind);
        var values = entry.GetProperty("values");
        Assert.Equal(recorded, values.GetProperty("recorded").GetInt32());
        Assert.Equal(unknown, values.GetProperty("unknown").GetInt32());
        Assert.Equal(unrecorded, values.GetProperty("unrecorded").GetInt32());
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
