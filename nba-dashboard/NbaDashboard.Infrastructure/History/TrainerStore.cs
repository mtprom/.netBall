using System.Text.Json;
using System.Text.Json.Serialization;

namespace NbaDashboard.Infrastructure.History;

public sealed record TrainerPair(bool Anonymous, ScoringSummary Left, ScoringSummary Right);
public sealed record TrainerVote(string Choice, PreferenceReason? Reason, DiscoveryFlags LeftFlags, DiscoveryFlags RightFlags);
public sealed record TrainerState(Guid Revision, TrainerPair[] Pairs, TrainerVote[] Decisions);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TrainerCommand(Guid RequestId, Guid Revision, [property: JsonRequired] int TrialIndex,
    string? Choice, PreferenceReason? Reason, DiscoveryFlags LeftFlags, DiscoveryFlags RightFlags);

// One owner, one bounded batch. Only the offline producer can prepare trials.
public sealed partial class TrainerStore(string path)
{
    private sealed record Entry(TrainerPair Display, DecisionStory Left, DecisionStory Right, bool Swapped,
        string SamplingReason, string Model);
    private sealed record Change(TrainerCommand Command, DateTimeOffset Time);
    private sealed record Batch(Guid InitialRevision, Entry[] Entries, List<Change> Changes,
        PendingReview? Pending = null, ApprovedReview[]? Versions = null)
    {
        public Guid Revision => Changes.Count == 0 ? InitialRevision : Changes[^1].Command.RequestId;
    }

    private readonly object gate = new();

    public void Prepare(IEnumerable<(ScoringTrial Trial, string SamplingReason, string Model)> trials)
    {
        var entries = trials.Select(item =>
        {
            var trial = item.Trial;
            ArgumentException.ThrowIfNullOrWhiteSpace(item.SamplingReason);
            ArgumentException.ThrowIfNullOrWhiteSpace(item.Model);
            return new Entry(new(trial.Anonymous, trial.Left, trial.Right),
                ScoringDecision.Snapshot(trial.DisplayLeft), ScoringDecision.Snapshot(trial.DisplayRight),
                trial.Swapped, item.SamplingReason, item.Model);
        }).ToArray();
        Write(new(Guid.NewGuid(), entries, []), false);
    }

    private void Write(Batch batch, bool overwrite)
    {
        var temp = path + "." + Guid.NewGuid();
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, batch);
                stream.Flush(true);
            }
            File.Move(temp, path, overwrite);
        }
        finally { File.Delete(temp); }
    }

    private Batch Read() => JsonSerializer.Deserialize<Batch>(File.ReadAllBytes(path)) ?? throw new InvalidDataException();

    public IReadOnlyList<ScoringDecision> Decisions() => Replay(Read());

    private static List<ScoringDecision> Replay(Batch batch)
    {
        var decisions = new List<ScoringDecision>();
        foreach (var (command, time) in batch.Changes)
        {
            var index = command.TrialIndex;
            if (command.Choice is { } name)
            {
                if (index != decisions.Count || index >= batch.Entries.Length ||
                    !Enum.TryParse<TrialChoice>(name, out var choice) || choice.ToString() != name)
                    throw new ArgumentException("Invalid trial or choice.");
                var entry = batch.Entries[index];
                decisions.Add(new(entry.Left, entry.Right, entry.Swapped, entry.Display.Anonymous,
                    choice, entry.SamplingReason, entry.Model, time));
            }
            else if (index < 0 || index != decisions.Count - 1 ||
                (command.Reason == null && command.LeftFlags == 0 && command.RightFlags == 0))
                throw new ArgumentException("Expected feedback on the last decision.");

            decisions[index].AddFeedback(command.Reason, command.LeftFlags, command.RightFlags);
        }
        return decisions;
    }

    public TrainerState? Execute(TrainerCommand? command = null)
    {
        lock (gate)
        {
            var batch = Read();
            var append = command != null && batch.Changes.LastOrDefault()?.Command != command;
            if (append)
            {
                if (command!.Revision != batch.Revision || command.RequestId == Guid.Empty ||
                    command.RequestId == batch.InitialRevision ||
                    batch.Changes.Any(c => c.Command.RequestId == command.RequestId))
                    return null;
                batch.Changes.Add(new(command, DateTimeOffset.UtcNow));
                batch = batch with { Pending = null };
            }
            var decisions = Replay(batch);
            if (append) Write(batch, true);
            return new(batch.Revision, batch.Entries.Select(e => e.Display).ToArray(),
                decisions.Select(d => new TrainerVote(d.Choice.ToString(), d.Reason, d.LeftFlags, d.RightFlags)).ToArray());
        }
    }
}
