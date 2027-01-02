# Historical acceptance for the Morning Paper

112 different edition dates went through the release on January 2, 2027. [report.csv](report.csv) has one row for each, with the frozen input checksums, the expected and printed lead, the evidence checksum and the reason for anything left out.

| Group | Dates | Result |
| --- | ---: | --- |
| Nights since 2015, through the real morning path | 97 | 80 complete, 12 limited, 5 not published |
| Nights from 1946 to 2012, from the private archive | 15 | 15 limited, with no stories or scores |

No printed score, point total, player, team, lead, ranking or "last time" line was wrong. Every complete paper came out byte for byte the same after later games, later trades and the rest of the season log were removed.

## What each case checks

- **Expected** comes from [oracle.py](oracle.py), which recomputes the rules from the Moore and Walsh archive. It shares no code or data with the worker.
- **Actual** comes from `desk tick` and `desk morning` with the clock set to that morning in Chicago, recorded NBA answers and an isolated copy of the database.
- [check.py](check.py) compares scores, identities, point splits, every number in a player's game strip, the ranking, the teams covered, "last time" lines, this day in history, and words that claim more than the evidence supports.

## Limits

- **Nobody knows what was available on those mornings.** The NBA answers and box scores were collected in January 2027. The `known_at` column says so for each case.
- **The 15 early nights only prove that the desk stays silent.** The archive lacks the minutes or second source it asks for, so none of them prints a story.
- Most older scoreboards were recorded from `scoreboardv3` and converted to the older layout, because `scoreboardv2` no longer answers for them.
- Playoff, play-in, Cup final and All-Star nights aren't covered by the paper. They print limited or not at all.
- Three differences are explained in the report. One is a game the archive lacks. Two are career highs printed as season highs, because 49 games from March and April 2026 are stored as 0–0.
- No case covers a night whose official box score was corrected after publication.

## Run it again

The recorded answers and the archive are private and stay outside Git. On the rehearsal host, [rig/](rig) needs the `rig` folder, `frozen/` answers, `logs/` season files and an isolated PostgreSQL copy named `base`, plus copies `leak1` to `leak3`.

```sh
docker build -t netball-rehearsal-worker -f NbaDashboard.Worker/Dockerfile .
docker build -t netball-rehearsal-rig ops/history/acceptance/rig
./accept a < rig/dates.csv        # the morning path with every file on disk
./accept b < rig/dates.csv        # the same mornings with later data removed
python3 rig/inputs.py acc-a- > inputs.csv
python3 check.py collected        # writes report.csv, exits 1 on any unexplained difference
```

`rig/morning.py m1 s01` rehearses one of the release-morning situations against a stand-in for Telegram.
