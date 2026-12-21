using System.Text.Json;
using System.Text.Json.Serialization;

namespace NbaDashboard.Infrastructure.History;

// Offline practice only. The caller owns the ordered private trials and event metadata.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PracticeChoice(
    [property: JsonRequired] int TrialIndex,
    [property: JsonRequired] bool Swapped,
    [property: JsonRequired] string Choice,
    PreferenceReason? Reason,
    [property: JsonRequired] DiscoveryFlags LeftFlags,
    [property: JsonRequired] DiscoveryFlags RightFlags)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static ScoringDecision Read(string json, IReadOnlyList<ScoringTrial> trials,
        string samplingReason, string activeModelVersion, DateTimeOffset decidedAt)
    {
        var input = JsonSerializer.Deserialize<PracticeChoice>(json, Options) ?? throw new JsonException();
        if (input.TrialIndex < 0 || input.TrialIndex >= trials.Count)
            throw new ArgumentOutOfRangeException(nameof(TrialIndex));
        if (!Enum.TryParse<TrialChoice>(input.Choice, out var choice) || choice.ToString() != input.Choice)
            throw new ArgumentException("Expected a named trial choice.", nameof(Choice));

        var decision = new ScoringDecision(trials[input.TrialIndex], choice, samplingReason,
            activeModelVersion, decidedAt, input.Swapped);
        decision.AddFeedback(input.Reason, input.LeftFlags, input.RightFlags);
        return decision;
    }
}
