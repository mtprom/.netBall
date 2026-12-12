# .netBall handoff

Updated December 12, 2026 · Local checkout · Hosted demo offline

**Active plan** · [Daily feature engine](docs/plans/daily-feature-engine.md) · Provisional order. If the owner's `docs/plans/implementation-plan.md` is present, follow [the plan index](docs/plans/README.md) first.

## Next action

**D2 — Check season coverage against player IDs.** In [WorkerIngestionTests](nba-dashboard/tests/NbaDashboard.Api.Tests/WorkerIngestionTests.cs), compare matching rosters with a game where the advanced rows replace one player. A season must stay incomplete while that game needs a retry. See [the worker](nba-dashboard/NbaDashboard.Worker/Jobs/SyncBoxScoresJob.cs) and the acceptance criteria in the active plan.

## Current state

- The [coding workflow](tools/netball/README.md) and [decision log](docs/decisions/README.md) are available in this branch. The Morning Paper prototype is separate local work. Check which files exist before resuming a task.
- No real data, host access or deployment is needed for D2.

## Last checks

December 12, 2026. All nine runner tests and the skill structure check passed. Take a fresh baseline before application edits. Application and deployment checks were not run for the workflow commit.
