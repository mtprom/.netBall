# Private comparison session

The public site excludes the trainer page and blocks `/api/private`. `npm run build -- --config vite.trainer.config.ts` builds it separately into `dist-trainer`. The page contains only a sign-in form until the API returns a session. The existing Vite HTTP proxy cannot serve private sessions. Use a single HTTPS origin with HTTPS to the API as well. The development-only Vite mode `trainer` remains isolated practice with synthetic examples.

1. Offline, pass a bounded sequence of (ScoringTrial, sampling reason, active model version) tuples to `new TrainerStore(path).Prepare(trials)`. Use a new absolute file path in a persistent owner-only directory outside any web root or repository. Preparation refuses to overwrite a session. The source producer owns sampling, anonymity and random order.
2. Configure the API with `Trainer__File` and `Trainer__OwnerToken` via private configuration. Use a unique high-entropy random bearer credential of at least 32 characters. Never put it in Vite configuration, URLs or logs. Missing configuration disables the endpoint. Restart with a replacement token to revoke access.
3. Sign in on the private page. The token stays in memory until sign-out or reload. After an uncertain save, reload the saved session before choosing again. The previous choice accepts a reason and additive quality flags, including after the final pair.
4. Read `new TrainerStore(path).Decisions()` offline to reconstruct the private events. Keep backups private. Each write validates and atomically replaces the entire batch, so use one API process and one writer per file. Multiple replicas and large histories require a transactional store.

The API accepts GET and POST at `/api/private/trainer`. Use the returned opaque revision and a fresh request UUID per change. A choice targets the next zero-based trial index. Feedback omits choice and targets the preceding index. An exact retry of the latest command returns the current state. A stale revision returns 409. Browser requests never specify story identifiers, features or display order.

The synthetic example in `tests/NbaDashboard.Api.Tests/TrainerTests.cs` uses isolated test hosts. Normal API startup may migrate a configured database.

## Local rehearsal and historical review

Run from the repository root with .NET 8, Python 3, installed frontend dependencies and cached NuGet packages. The standalone host serves the built trainer and its assets on loopback with the same authenticated API handler. It never starts the dashboard API or worker. Use a trusted localhost certificate and matching unencrypted PEM key kept in an owner-only directory. Set CERT and KEY to those paths. Keep private files outside the build directory.

The following rehearsal uses **fictional** performances. Keep its choices separate from any owner dataset. The private UI identifies the players as fictional on named trials. The first seven days provide prior context. December 8 supplies training and December 9 supplies evaluation.

```sh
umask 077
T=tools/netball/trainer
D=$(mktemp -d)
echo "$D"
dotnet restore "$T" --source "$HOME/.nuget/packages" -p:NuGetAudit=false
dotnet build "$T" --no-restore -m:1
npm run build --prefix nba-dashboard/nba-frontend -- --config vite.trainer.config.ts --outDir "$D/dist"
trainer_local() { dotnet "$T/bin/Debug/net8.0/Trainer.dll" "$@"; }
hash=$(python3 "$T/fictional.py" "$D/fictional")
batch="$D/fictional"
cutoff=2023-12-09
trainer_local prepare "$batch/snapshot.json" "$hash" "$cutoff" "$batch/session" "$batch/names.json"
```

For an **approved historical batch**, replace the fictional generator and its variables with a persistent private batch directory, an independently pinned v1 historical snapshot digest, and a fixed evaluation start date. Use one coverage request with an independently verified schedule and playing rosters. Supply a checked names.json object mapping canonical player IDs to display names. Never clear inventory flags. Both Moore v570 extracts fail the coverage gate. No real owner session is available from those files.

Keep the original inputs, hash and cutoff with the session. Preparation refuses an existing session. Use the same serve command to resume. Generate a new token each time and paste it privately into the page. On macOS this example puts it on the clipboard. Clear the clipboard after signing in.

```sh
export Trainer__OwnerToken=$(openssl rand -hex 32)
printf %s "$Trainer__OwnerToken" | pbcopy
trainer_local serve "$batch/session" "$D/dist" "$CERT" "$KEY"
```

Open https://localhost:7443/trainer.html on this computer. Use responsive browser mode for a phone-sized rehearsal. A physical phone needs separately authorized secure access. Stop the host with Ctrl-C before reviewing.

```sh
unset Trainer__OwnerToken
trainer_local review "$batch/snapshot.json" "$hash" "$cutoff" "$batch/session" > "$batch/review.json"
```

Only lead-eligible performances enter the sampler. Each round draws up to four earlier pairs and one held-out pair, stopping after 20 rounds or exhaustion. Randomized sides and alternating identity modes span both sets. A partial session can be reviewed. Only directional choices count. A missing candidate means no training wins. A null agreement rate means no held-out wins in that group. Check sample sizes before interpreting agreement. The report includes the source version, baseline comparison, stability and changed lead IDs. It cannot promote weights.

## Review and recover offline versions

Keep the host stopped throughout review, approval and rollback. Use one writer and the same updated binary for every operation. Older hosts may discard version fields when saving choices. Only the owner should have filesystem access. The commands below rehearse a **fictional** session only. No browser route accepts approval. The offline version never changes production, the baseline comparison or the pairs already prepared.

Read the entire private review before making any decision. Compare Decisions with TrainingCount and EvaluationCount. Inspect ProposedWeights and Units, held-out Overall, Identified and Anonymous agreement against baseline, Stability and Limitations. ChangedLeads pairs the original and proposed performances by date, with points and prior averages. These examples can include training dates. A small held-out set gives little evidence about future choices.

Review saves a pending identifier in the session without changing the active version. ApprovalId is null without fitted weights and at least one directional evaluation choice. Each new review replaces the identifier. A saved choice, feedback, approval or rollback invalidates it. Approval recomputes the report from the pinned snapshot and current decisions. A mismatch requires fresh review.

For an explicit fictional approval, enter the exact ApprovalId from the report when prompted by read. Keep all outputs private.

```sh
read -r approval_id
trainer_local approve "$batch/snapshot.json" "$hash" "$cutoff" "$batch/session" "$approval_id"
trainer_local status "$batch/session"
```

To rehearse recovery, review after five directional choices, approve as above, then resume the fictional session and add more choices. Stop the host, review and approve the new candidate. Check status in a fresh process. Enter its OfflineVersion below to restore the preceding approval, including the original timestamp, report and weights.

```sh
read -r active_id
trainer_local rollback "$batch/session" "$active_id"
trainer_local status "$batch/session"
```

Rollback removes the current version from the stack. Repeating with the restored ID returns to baseline after the first approval is removed. Choices remain intact. Keep private backups for any longer-term audit needs.
