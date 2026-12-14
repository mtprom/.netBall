# Local historical replay

The P1 staging demonstration reads six approved local CSVs from [Eoin Moore’s dataset](https://www.kaggle.com/datasets/eoinamoore/historical-nba-data-and-player-box-scores), version 570. It checks the six SHA-256 values pinned in [moore.py](moore.py) against the extracted files. It does no downloading. The approval covers this local P1 run only. Keep all source rows and generated reports out of Git.

The December 8 audit recorded the dataset’s CC0 label and a checksum for each file. The local run used six individual public downloads at the pinned version, one at a time. Do not assume approval for scheduled retrieval, publication, redistribution, or a different version. No ABA source is enabled.

## Reproduce

Use Python 3.9+ and .NET 8 with the project packages already cached. From the repo root, point the last command at a private directory containing Games, TeamStatistics, PlayerStatistics, PlayerStatisticsExtended, Players and TeamHistories, each with its original `.csv` extension.

```sh
dotnet restore tools/netball/history/History.csproj --source "$HOME/.nuget/packages" -p:NuGetAudit=false
dotnet build tools/netball/history/History.csproj --no-restore -m:1
python3 -B -m unittest discover -s tools/netball/history
python3 -B tools/netball/history/moore.py /path/to/approved-v570
```

The runner reads the CSVs twice, stages two independent sets of snapshots via [HistoricalOfflineBatch](../../../nba-dashboard/NbaDashboard.Infrastructure/History/HistoricalOfflineBatch.cs) and compares the snapshots, reports and quarantine files by hash. Compare the printed counts and hashes with [the acceptance result](acceptance-v570.json). Private output lives under the temporary path printed at startup. Each row reference names a pinned file and a one-based CSV record number including the header.

## What the evidence supports

The 2023–24 window matches the [published regular season](https://pr.nba.com/2023-24-nba-regular-season-schedule/). The 1946–47 window spans the supplied November 26 to March 30 sample within the [inaugural BAA season](https://en.wikipedia.org/wiki/1946%E2%80%9347_BAA_season). Both extracts use provider prefix 002. The 66 modern Cup games included in this category count once. The modern control totals cover 1,230 games, 103,739 field goals made, 218,702 attempted and 280,960 points before quarantine. Only 18 of the early reference count of 331 games are present.

The adapter checks team scores against the game record and player sums. It checks dated franchise identities, player directory keys, team orientation and overlapping basic and extended fields. Two recurrent name variants retain the same provider IDs. Historical zero-filled minutes and absent ratings stay unrecorded. A roster row needs explicit nonparticipation or positive activity evidence. A zero-minute row can have points. Ambiguous participation holds the whole game out, with source references and every detected score discrepancy retained.

The ledger compares accepted games with the team file. The modern playing inventory comes from extended boxes. Early counts describe only rows with positive activity evidence. The early team check can match a score without a verified roster. All six ledger entries have a null continuous start. A complete independently verified player history would require additional evidence.
