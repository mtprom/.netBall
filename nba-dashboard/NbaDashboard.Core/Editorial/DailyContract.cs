namespace NbaDashboard.Core.Editorial;

// Wire contract for a single provider day. All child records inherit the issue scope.
public record DailyRevision(
    int SchemaVersion, string EditionId, int Revision, string RevisionId, string? PreviousRevisionId,
    bool Synthetic, string Kind, string Status, string? Reason, DateTimeOffset? PublishedAt,
    string League, string Competition, string Season, DateOnly ProviderDate,
    DateOnly EditionDate, string TimeZone, DateTimeOffset Cutoff,
    DailySource Source, DailyRules Rules, FieldCoverage[] Coverage,
    VerifiedResult[] Results, DailyStory[] Stories);

public record DailySource(string SnapshotId, string Provider, string Version, string Rights,
    DateTimeOffset RetrievedAt, DateTimeOffset? AvailableAt);

public record DailyRules(string Coverage, string Ranking, string Claims, string Rendering, int Seed);

public record FieldCoverage(string Field, int Expected, int Observed, DateOnly? VerifiedFrom,
    CoverageGap[] Gaps);

public record CoverageGap(string GameId, int TeamId, int PlayerId, string State);

public record VerifiedResult(string GameId, string SnapshotId, string ProofStatus,
    int HomeTeamId, string Home, int HomePoints, int AwayTeamId, string Away, int AwayPoints);

public record DailyStory(string StoryId, string RevisionId, string Headline, DailyClaim Claim);

public record DailyClaim(string ClaimId, string Predicate, int Value, string Unit,
    string ProofStatus, string ProofFingerprint, GameEvidence Evidence);

// Single-game evidence. A team margin has no player, unlike a recorded zero.
public record GameEvidence(string SnapshotId, string GameId, int TeamId, int TeamPoints,
    int? PlayerId, int? PlayerPoints, int? TeammatePoints);
