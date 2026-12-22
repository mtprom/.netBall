using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using NbaDashboard.Core.Editorial;

namespace NbaDashboard.Infrastructure.History;

public static class HistoricalOfflineBatch
{
    private static readonly HashSet<Type> SnapshotObjectTypes =
    [
        typeof(Snapshot), typeof(AppearanceRow), typeof(PlayedLine), typeof(Field<int>), typeof(Field<decimal>),
        typeof(CoverageRequest), typeof(HistoricalStageGame), typeof(HistoricalStageScope), typeof(HistoricalStageTeam),
        typeof(HistoricalStageWindow), typeof(HistoricalSeasonWindow), typeof(HistoricalIdentityDecision),
        typeof(HistoricalIdentityKey), typeof(HistoricalCoverageExpectations), typeof(HistoricalExpectedGame),
        typeof(HistoricalAppearanceKey)
    ];

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver
        {
            Modifiers =
            {
                type =>
                {
                    // .NET 8 otherwise supplies defaults for omitted constructor arguments.
                    if (SnapshotObjectTypes.Contains(type.Type))
                    {
                        foreach (var property in type.Properties)
                            property.IsRequired = property.Name is not
                                ("identitySourceVersion" or "value" or "sourceInventoryOnly" or "sourceRosterOnly");
                    }

                    if (type.Type == typeof(HistoricalAppearance))
                    {
                        type.PolymorphismOptions = new()
                        {
                            DerivedTypes =
                            {
                                new JsonDerivedType(typeof(HistoricalAppearance.Played), "played"),
                                new JsonDerivedType(typeof(HistoricalAppearance.DidNotPlay), "dnp")
                            }
                        };
                    }
                }
            }
        }
    };

    // The checksum is supplied independently of the snapshot. An existing report
    // is reusable only when it matches the complete evidence of this run.
    public static void Run(string snapshotPath, string expectedSha256, string reportPath)
    {
        var (snapshot, staged, checksum) = Load(snapshotPath, expectedSha256);
        var coverage = snapshot.Coverage.SelectMany(item => Enum.GetValues<HistoricalCoverageField>()
            .Select(field => HistoricalCoverageLedger.Measure(new(item.Season, item.Interval, field),
                item.Expectations, staged, snapshot.SourceVersion))).ToArray();
        var report = JsonSerializer.SerializeToUtf8Bytes(new
        {
            SchemaVersion = 1,
            snapshot.SourceVersion,
            SnapshotSha256 = checksum,
            staged.Accepted,
            staged.Rejected,
            Coverage = coverage
        }, Json);

        SaveReport(Path.GetFullPath(reportPath), report);
    }

    private static (Snapshot, HistoricalStageResult, string) Load(string snapshotPath, string expectedSha256)
    {
        var snapshotBytes = File.ReadAllBytes(snapshotPath);
        var checksum = Convert.ToHexString(SHA256.HashData(snapshotBytes)).ToLowerInvariant();
        if (!string.Equals(checksum, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Historical snapshot SHA-256 mismatch.");

        var snapshot = JsonSerializer.Deserialize<Snapshot>(snapshotBytes, Json);
        if (snapshot is null || snapshot.SchemaVersion != 1 || string.IsNullOrWhiteSpace(snapshot.SourceVersion))
            throw new InvalidDataException("Expected a version 1 historical snapshot with a source version.");

        if (snapshot.Games.Any(row => string.IsNullOrWhiteSpace(row.SourceRow)) ||
            snapshot.Appearances.Any(row => string.IsNullOrWhiteSpace(row.SourceRow)))
            throw new InvalidDataException("Historical snapshot rows require source references.");

        if (snapshot.Coverage.Select(item => (item.Season, item.Interval)).Distinct().Count() !=
            snapshot.Coverage.Count)
            throw new InvalidDataException("Historical snapshot contains duplicate coverage requests.");

        var staged = HistoricalStaging.Stage(snapshot.Games, snapshot.Appearances.Select(row => row.ToStageRow()),
            snapshot.Windows.ToDictionary(window => window.SeasonStartYear), snapshot.IdentityDecisions);
        return (snapshot, staged, checksum);
    }

    // One independently checked interval per batch. Replay each date with its own
    // schedule prefix so later games never enter the pregame window.
    public static ScoringReplay[] TrainerEditions(string snapshotPath, string expectedSha256)
    {
        var (snapshot, staged, _) = Load(snapshotPath, expectedSha256);
        var request = snapshot.Coverage.Single();
        var expected = request.Expectations;
        var coverage = HistoricalCoverageLedger.Measure(
            new(request.Season, request.Interval, HistoricalCoverageField.Points),
            expected, staged, snapshot.SourceVersion);
        if (coverage.ContinuousVerifiedStart != request.Interval.FirstDate)
            throw new InvalidDataException("Trainer requires verified points coverage. Source inventories cannot qualify.");

        return expected.Games.Select(g => g.Date).Distinct().Order().Select(date =>
        {
            var games = expected.Games.Where(g => g.Date <= date).ToArray();
            var ids = games.Select(g => g.CanonicalGameId).ToHashSet();
            var prefix = expected with
            {
                Games = games,
                PlayingAppearances = expected.PlayingAppearances.Where(a => ids.Contains(a.CanonicalGameId)).ToArray()
            };
            return HistoricalBreakouts.Replay(staged, snapshot.SourceVersion, prefix,
                request.Season, request.Interval.FirstDate, date);
        }).ToArray();
    }

    private static void SaveReport(string path, byte[] report)
    {
        var temporary = Path.Combine(Path.GetDirectoryName(path)!, $".history-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temporary, report);
            try
            {
                File.Move(temporary, path);
            }
            catch (IOException) when (File.Exists(path))
            {
                if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(report))
                    throw new InvalidDataException("Existing historical report differs from the replay.");
            }
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private sealed record Snapshot(int SchemaVersion, string SourceVersion,
        IReadOnlyList<HistoricalStageGame> Games, IReadOnlyList<AppearanceRow> Appearances,
        IReadOnlyList<HistoricalStageWindow> Windows, IReadOnlyList<HistoricalIdentityDecision> IdentityDecisions,
        IReadOnlyList<CoverageRequest> Coverage);

    private sealed record CoverageRequest(HistoricalStageScope Season, HistoricalSeasonWindow Interval,
        HistoricalCoverageExpectations Expectations);

    private sealed record AppearanceRow(string SourceRow, string RawGameId, HistoricalGameLeague League,
        int TeamId, int PlayerId, string? IdentitySourceVersion, PlayedLine? Played)
    {
        public HistoricalStageAppearance ToStageRow() => new(SourceRow, RawGameId, League, TeamId,
            new(PlayerId, Played is null ? new HistoricalAppearance.DidNotPlay()
                : new HistoricalAppearance.Played(Played.Points.ToField(), Played.Minutes.ToField(),
                    Played.NetRating.ToField())), IdentitySourceVersion);
    }

    private sealed record PlayedLine(Field<int> Points, Field<decimal> Minutes, Field<decimal> NetRating);

    private sealed record Field<T>(HistoricalFieldState State, T? Value) where T : struct
    {
        public HistoricalField<T> ToField() => (State, Value) switch
        {
            (HistoricalFieldState.Recorded, { } value) => HistoricalField<T>.Recorded(value),
            (HistoricalFieldState.Unknown, null) => HistoricalField<T>.Unknown,
            (HistoricalFieldState.Unrecorded, null) => HistoricalField<T>.Unrecorded,
            _ => throw new InvalidDataException("Historical field state and value disagree.")
        };
    }
}
