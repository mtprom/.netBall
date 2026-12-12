# Using the .netBall coding workflow

Ask for a change in this repo. [AGENTS.md](../../AGENTS.md) points Codex to the [project skill](../../.agents/skills/netball-change/SKILL.md). To invoke it by name in a new chat, start with `$netball-change`.

> $netball-change Check whether the season audit agrees with the per-game coverage check. Use synthetic fixtures only.

The lead owns all edits. A reader can investigate a separate question in parallel. For higher-risk work a fresh reviewer tries to disprove the outcome. The lead verifies concerns and gets one repair attempt. Small changes stay solo. The workflow runs in the coding conversation and adds no runtime dependencies to the dashboard.

**Limits.** Subagents inherit the session's access. The skill requests read-only behavior. Use a separate read-only sandbox for a hard write boundary, restrict network and connected tools, and keep credentials away from coding sessions. The check runner executes the checkout's test and build code. Inspect unfamiliar changes to those inputs before authorizing them. Tests can start an in-process test host with fake clients and SQLite. No live services, app launch, Docker, SSH or database credentials are needed.

## What the lead runs

The runner uses Python 3.9+ standard library on macOS/Linux. Backend checks need the .NET 8 SDK with packages restored. Frontend checks need Node, npm and existing local dependencies. From repo root, before edits, run one of `backend`, `frontend` or `both`.

```sh
python3 tools/netball/check.py baseline both
```

After edits, substitute the printed run ID and relevant test class. Omit the focus for frontend-only work.

```sh
python3 tools/netball/check.py verify RUN_ID --focus WorkerIngestionTests
```

- A baseline records observations, including failing checks. Capture success exits 0. Keep the same checkout, temporary directory and ID for both attempts. Use a fresh baseline for each task.
- Focus uses a VSTest fully qualified name substring. A missing, skipped or failing focused test blocks broader verification. The backend then checks the solution with `--no-restore`. The parser assumes the solution's current single test project. It compares test names, outcomes and assertion messages. Renamed or removed cases need review.
- Frontend checks run Vite into a temporary directory, TypeScript and ESLint separately. A failure fingerprint includes exit code and command output. Changing diagnostics may require manual inspection. A failing configuration can mask source errors.
- Verify exits 0 only when all requested checks pass with no missing cases. Exit 1 means failures, skips or missing checks, including unchanged issues. Exit 2 means verification was blocked, such as an invalid focus or unavailable test runner. Read the summary and logs before deciding what to fix.
- Repeat the same verify command once for a confirmed issue. The runner remembers the original focus and cases. A third attempt is blocked. This limit applies per run ID. The lead handles review and acceptance in chat.
- The printed system temporary directory holds the baseline, command logs, test reports, temporary frontend build and per-attempt results. Keep these local. They can contain test data. No telemetry, package installs, commit, merge or deployment steps are built into the runner.

Test the runner independently without .NET or Node using `python3 -B -m unittest discover -s tools/netball -v`.

## Example review

For a change to [box score coverage](../../nba-dashboard/NbaDashboard.Worker/Jobs/SyncBoxScoresJob.cs), the lead can inspect the per-game rule while an explorer checks the season audit. Ask the reviewer for a counterexample where the checks disagree. Equal counts with different player IDs make a useful fixture for [worker tests](../../nba-dashboard/tests/NbaDashboard.Api.Tests/WorkerIngestionTests.cs).
