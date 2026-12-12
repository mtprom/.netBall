# Daily feature engine

**Provisional working plan · December 12, 2026.** This records the local implementation and suggested next steps. The owner's roadmap takes priority. See the [plan index](README.md).

The goal is to feature a meaningful performance from the previous day, or an exact-date historical story when suitable evidence exists. Keep unsupported claims out of the edition.

## Separate local prototype

The local prototype demonstrated D1 (select a daily lead and support optional editing) and D1a (compare a fictional scoring performance with a verified prior high). These changes are outside this branch. Check for them before resuming D3 or D4.

## Proposed sequence

- [ ] **D2 — Align season and game coverage checks.** Reproduce the equal-count, mismatched-player case with a scripted client and in-memory SQLite. In [SyncBoxScoresJob](../../nba-dashboard/NbaDashboard.Worker/Jobs/SyncBoxScoresJob.cs), require matching nonempty player ID sets for each expected game. A mismatch must retain the retry marker and prevent a new completed-season marker. The matching control must still complete. Run focused worker tests and the solution. Report PostgreSQL limitations separately. Leave existing database markers untouched.
- [ ] **D3 — Define evidence for a prior scoring high.** After D2, specify the player, competition, time cutoff and coverage required to make a claim. Exercise transfers, ties, missing games and exclusion of the featured game with synthetic examples. Passing the season audit alone cannot establish career coverage.
- [ ] **D4 — Use supported comparisons in the daily edition.** Depends on D3 and verified source coverage. Test a supported claim, incomplete history and an editorial override. Keep the scope and both numbers visible. See the [editorial decisions](../decisions/README.md).
- [ ] **D5 — Validate an exact-date fallback.** Requires a verified archive. Test a quiet slate, a missing anniversary and February 29. Suppress unsupported stories and preserve the original event year.
