using System.Security.Cryptography;
using System.Text.Json;

namespace NbaDashboard.Infrastructure.History;

public sealed record TrainerReport(string Source, string SnapshotSha256, DateOnly EvaluationStart,
    Guid Revision, int Decisions, ScoringReview Review);
public sealed record ApprovedReview(string Id, DateTimeOffset ApprovedAtUtc, TrainerReport Report);

// Offline only, with the comparison host stopped. Keep decisions and versions in one atomic file.
public sealed partial class TrainerStore
{
    private sealed record PendingReview(Guid Nonce, string Id);

    public ApprovedReview? Active() => Read().Versions?.LastOrDefault();

    public (TrainerReport Report, string? ApprovalId) Review(TrainerBatch replay, string source,
        string hash, DateOnly cutoff, string? approve = null)
    {
        lock (gate)
        {
            var batch = Read();
            var decisions = Replay(batch);
            var report = new TrainerReport(source, hash, cutoff, batch.Revision, decisions.Count,
                replay.Review(decisions));
            var eligible = report.Review is { ProposedWeights: not null, EvaluationCount: > 0 };
            var nonce = approve == null ? Guid.NewGuid() : batch.Pending?.Nonce;
            var id = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { nonce, report })));
            if (approve == null)
            {
                Write(batch with { Pending = eligible ? new(nonce!.Value, id) : null }, true);
                return (report, eligible ? id : null);
            }

            if (!eligible || batch.Pending?.Id != approve || id != approve)
                throw new InvalidDataException("Expected the latest evaluated review for this exact session and snapshot.");

            ApprovedReview version = new(id, DateTimeOffset.UtcNow, report);
            Write(batch with { Pending = null, Versions = [.. batch.Versions ?? [], version] }, true);
            return (report, id);
        }
    }

    public ApprovedReview? Rollback(string activeId)
    {
        lock (gate)
        {
            var batch = Read();
            if (batch.Versions is not { Length: > 0 } versions || versions[^1].Id != activeId)
                throw new InvalidDataException("Expected the current offline approval ID.");
            var prior = versions[..^1];
            Write(batch with { Pending = null, Versions = prior }, true);
            return prior.LastOrDefault();
        }
    }
}
