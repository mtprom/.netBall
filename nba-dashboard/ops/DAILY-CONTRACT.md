# Daily v1 offline responses

Use these examples to develop against the [C# records](../NbaDashboard.Core/Editorial/DailyContract.cs) and [reader](../nba-frontend/src/api/daily.ts). From `nba-dashboard` with restored .NET 8 packages, existing frontend dependencies and Node with built-in TypeScript stripping (tested on Node 25), run the following.

```sh
dotnet build NbaDashboard.Worker --no-restore -m:1
dotnet NbaDashboard.Worker/bin/Debug/net8.0/NbaDashboard.Worker.dll desk contract 2024-03-01 complete
dotnet NbaDashboard.Worker/bin/Debug/net8.0/NbaDashboard.Worker.dll desk contract 2024-03-01 incomplete
node --test nba-frontend/tests/daily.test.mjs
cd nba-frontend
./node_modules/.bin/tsc --noEmit --strict --noUnusedLocals --noUnusedParameters --target ES2020 --module esnext --moduleResolution bundler --jsx react-jsx --skipLibCheck src/pages/DailyPage.tsx
```

The desk commands print JSON to stdout. The [reader tests](../nba-frontend/tests/daily.test.mjs) launch the built worker only in offline desk modes. Both examples work with the existing `/daily?demo` preview when supplied as `/desk-demo.json`. Keep fictional files out of public builds. The live route reads [version 2 files](EDITION-FORMAT.md) marked `nba`.

## Replay through SQLite and React

From `nba-dashboard`, run the following with the test project packages restored.

```sh
node --test nba-frontend/tests/daily-replay.test.mjs
```

The [render test](../nba-frontend/tests/daily-replay.test.mjs) runs [DailyReplayTests](../tests/NbaDashboard.Api.Tests/DailyReplayTests.cs). Each source version gets its own in-memory SQLite database. A fictional client supplies the finder and both box scores to the [worker job](../NbaDashboard.Worker/Jobs/SyncBoxScoresJob.cs). The test clears EF tracking and reloads the rows. The worker sums traditional player points. The fixture scoreboard stays separate so the projection can check those totals. A disputed score stops the example.

For March 1, 2024, the replay chooses the latest February 29 snapshot available by 07:00 Chicago time. Retrieval and availability coincide in these fixtures. A correction one .NET tick later changes Rivers' name, raises his score to 55 and FOX's total to 103, and supplies Lake's advanced row. Neither that version nor the next day's slate changes a byte of the earlier issue. Moving the correction to exactly 07:00 produces the changed lead in both scenarios.

The test passes the replayed JSON through `readDaily` and renders the page's [DailyView](../nba-frontend/src/pages/DailyPage.tsx) as static React markup. Temporary JSON is removed at the end. This checks the displayed copy and scores. Browser navigation, polling, PostgreSQL and durable historical snapshots are outside the test.

## What the examples prove

| Input | Coverage | Output |
| --- | --- | --- |
| complete | 3 finals, 30 scoring rows, 30 matching advanced rows | Three ordered stories. Rivers scored 54 against 48 by his teammates. Lake scored 51. SEA won by one. The current page displays the lead. |
| incomplete | 3 finals, 30 scoring rows, 29 matching advanced rows | Limited edition. The missing row belongs to team 3, player 30 in game 002demo002. The page explains the gap and shows three verified scores. |

[DailyExample](../NbaDashboard.Worker/Desk/DailyExample.cs) checks final scores against the game records independently of player availability. It preserves the [selector's](../NbaDashboard.Core/Editorial/MorningPaper.cs) all-or-nothing story rule. An absent advanced row says nothing about whether the player scored. The original [desk demo](README.md#replay-a-chicago-edition-date-offline) still waits on the incomplete slate. No edition is published by the contract command.

## Reading a response

- **Scope and time.** Schema version 1 covers a synthetic NBA regular-season slate. The season label is the start year using October rollover for this fixture. Provider date is the previous calendar day. Edition date is local to America/Chicago. Cutoff is 07:00 there, expressed as an instant with an offset. Retrieval and availability are frozen at 11:00 UTC. A null availability time means original availability is unknown. It cannot prove what was known that morning.
- **Source and coverage.** The snapshot ID is a SHA-256 digest of the fixture inputs used by the projection. Coverage inherits the source and one-day scope. Expected player identities come from the traditional box. Observed advanced rows must match game, team and player. A gap has state `unknown` and breaks the verified interval. A recorded zero is a value. Historical unrecorded and did-not-play rows are outside this fixture.
- **Evidence.** Each result has a verified score and source reference. A claim covers one game and links its snapshot, game, team and optional player. For share and scoring, the value is player points and the two scoring components sum to the team total. For finish, the value is the winning margin in points and all player components are null. The proof fingerprint includes the claim rule and the evidence. No cross-game or historical comparison is implied.
- **Revisions.** A story ID identifies the date, game, subject and angle independently of placement. Its revision binds proof to copy and rendering rules. The ordered stories array starts with the lead. The issue records coverage, ranking, claim and rendering versions and a seed. Both scenarios are independent reconstructions of revision 1 with the same edition ID, distinct revision IDs, no predecessor and no publication time. They are never appended to a release store. The hashes support comparison, not authentication.
- **Reader boundary.** The consumer rejects unknown schema versions, incompatible proof or units, and late snapshots. It accepts these reconstructions only in demo mode. The reader checks the supplied fields and scoring arithmetic. It does not recompute source hashes, verify natural language or retrieve missing facts. Real imports, saved corrections and historical replay from live data require separate work.
