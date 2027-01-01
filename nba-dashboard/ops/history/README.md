# Private archive and Daily rehearsal

Keep the raw tree, staging files, database dumps, report and rendered issues outside Git and the web root. This one-host import expects Docker, PostgreSQL 16 and Python 3.9+. It does not run the NBA client, migrations, Hangfire, Telegram or the publication clock.

## Stage once

Use a private directory with raw/moore, raw/walsh/csv, backups and a copy of this directory named import-v570. The ten files and SHA-256 values are pinned in [sources.json](sources.json). Keep all 14 audited files on disk. Walsh metadata and team history and the FiveThirtyEight reference stay outside the SQL projection. Use the original Moore v570 and Walsh v238 sources only. Check usage rights separately before releasing data.

From the private directory, take a fresh protected database backup and rehearse restoring it separately. Allow at least 10 GB free. The following disposable instance has no network, host mounts or port mappings.

```sh
docker run --pull never --name netball-history-check --network none --rm -d \
  -e POSTGRES_HOST_AUTH_METHOD=trust postgres:16 -c listen_addresses='' -c max_parallel_workers_per_gather=0
bash import-v570/trial
```

The raw transaction commits only inside the temporary instance. If normalization fails, fix the cause and use `bash import-v570/retry` against that same stage. A checksum or COPY failure requires a fresh trial. Stop on errors. Inspect the source counts, exclusions, matched finals, available fields and sample replays before installing.

## Install and verify

`bash import-v570/install` targets the existing nba_dashboard database in nba-dashboard-db-1. It checks the staged database, saves a private schema dump and restores it transactionally into a new history_v570 schema. A second invocation verifies the existing schema and compares counts without importing again. Keep the pre-import dump and the archive dump. A failed restore rolls back. To withdraw access stop running archive queries. No dashboard table, job or public file depends on the schema. Never automatically drop an existing schema. After verification remove only the temporary container with `docker stop netball-history-check`.

The inventory contains all catalog games. Query ready_games and appearances for reconciled regular-season (002) or postseason (004) rows. The coverage table describes observed fields only. Missing minutes are unknown. Non-scoring fields before 1996 are conservatively suppressed in appearances. Rows marked dnp, unknown or conflict remain in lines. Join ref and extra_ref to the corresponding raw table's ref for original values. Team scores stay separate in team_boxes. A missing team ID may be inferred from side and matching team name. Quarantine reasons overlap and include missing parents and Walsh-only IDs. Reconciliation gives no proof of continuous roster coverage, career records, or season highs.

## Rehearse a range privately

Run sample on the database host with inclusive provider dates. Feed its JSON lines to the built worker on a development machine. Use Node 25 and the frontend reader to review the result. Use a private working directory and replace the example paths.

```sh
set -eo pipefail
umask 077
bash import-v570/sample 2022-10-18 2023-04-09 > nights.jsonl
dotnet /path/to/NbaDashboard.Worker.dll desk archive-preview < nights.jsonl | gzip > editions.jsonl.gz
node /path/to/nba-dashboard/ops/history/review.mjs editions.jsonl.gz < nights.jsonl > report.csv
```

Only use trusted output from sample. The replay uses provider date plus one day, historical team labels, matching Walsh slate IDs, matched finals and single-game rules from the desk. It suppresses unproven nights, including dates beyond Walsh coverage. It never calls Tick. The result is retrospective and cannot establish the facts available at a historical morning cutoff. Keep it separate from scheduled issues.
