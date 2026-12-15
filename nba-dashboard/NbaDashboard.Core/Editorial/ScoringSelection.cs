namespace NbaDashboard.Core.Editorial;

public enum LeadDecision { HighestQualifyingScore, Outranked, BelowLeadThreshold }
public enum StoryPlacement { Lead, Brief, ShortlistOnly, LibraryOnly, BelowPublicationThreshold }

public sealed record ScoringDecision(int Rank, RankedScoringStory Candidate,
    LeadDecision LeadReason, StoryPlacement Placement);

public sealed class ScoringSelection
{
    // Provisional defaults for scoring-ranking:v1, pending historical replay.
    public string Version => "scoring-selection:v1";
    public decimal PublicationThreshold => 50m;
    public decimal LeadThreshold => 75m;

    public IReadOnlyList<ScoringDecision> Decisions { get; }
    public RankedScoringStory? Lead { get; }
    public IReadOnlyList<RankedScoringStory> Briefs { get; }
    public IReadOnlyList<RankedScoringStory> EditorPicks { get; }
    public IReadOnlyList<RankedScoringStory> Library { get; }

    // Accept verified claims from one current slate. Ranking consolidates related claims.
    public static ScoringSelection Select(IEnumerable<IScoringClaim> claims) =>
        new(ScoringRanking.Rank(claims));

    private ScoringSelection(IReadOnlyList<RankedScoringStory> ranked)
    {
        var decisions = new List<ScoringDecision>();
        var briefs = new List<RankedScoringStory>();
        var picks = new List<RankedScoringStory>();
        var library = new List<RankedScoringStory>();
        foreach (var candidate in ranked)
        {
            var score = candidate.Score.Total;
            var reason = score < LeadThreshold ? LeadDecision.BelowLeadThreshold
                : Lead is null ? LeadDecision.HighestQualifyingScore : LeadDecision.Outranked;
            StoryPlacement placement;
            if (score < PublicationThreshold)
                placement = StoryPlacement.BelowPublicationThreshold;
            else
            {
                library.Add(candidate);
                if (picks.Count == 10)
                    placement = StoryPlacement.LibraryOnly;
                else
                {
                    picks.Add(candidate);
                    if (reason == LeadDecision.HighestQualifyingScore)
                    {
                        Lead = candidate;
                        placement = StoryPlacement.Lead;
                    }
                    else if (briefs.Count < 2)
                    {
                        briefs.Add(candidate);
                        placement = StoryPlacement.Brief;
                    }
                    else
                        placement = StoryPlacement.ShortlistOnly;
                }
            }
            decisions.Add(new(decisions.Count + 1, candidate, reason, placement));
        }
        Decisions = decisions.AsReadOnly();
        Briefs = briefs.AsReadOnly();
        EditorPicks = picks.AsReadOnly();
        Library = library.AsReadOnly();
    }
}
