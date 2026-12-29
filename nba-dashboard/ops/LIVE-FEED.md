# Live scores, clock, quarters and neutral sites

Built from the [nba_api](https://github.com/swar/nba_api) project's documentation of `scoreboardv3` and `boxscoresummaryv3`. **No live reply has been seen.** `NBA_LIVE_FEED` is off by default, and the site then behaves as it did before.

With it on:

- `GET /api/games/{id}` also answers for a game that has started, with the clock, points by period and the time of the reading.
- `GET /api/games/upcoming` adds tip times, neutral sites and postponements. If the worker has no recent copy of `scoreboardv2`, it uses the `scoreboardv3` list.
- At 6:30 AM Eastern the worker adds quarters and neutral sites to the last three days' finals. They go in `SyncStates` under `game_facts_{id}`. There is no database migration. Older games keep "not available".

**Requests.** The site asks only while someone is reading. At most one slate request a minute (two from midnight to 4 AM Eastern, when late games belong to the day before), and one request every two minutes for each open game whose quarters are missing from the slate. After a failure it waits 2 minutes, then 15. Game requests go one at a time, so with many games open each one updates less often. The nightly job makes at most three slate requests, plus one per game if the slate has no quarters.

**When it fails.** An unreadable game keeps its last good reading and that reading's time. Quarters that don't add up to the score are left out. An old score keeps its own time, so the page says "Delayed" after five minutes. With no answer the pages work as they do with the feed off.

## Before turning it on

`feed-check` makes two NBA requests, prints the raw replies next to what the site read, and writes nothing. Run it on the server from `nba-dashboard`, with a real date and game ID.

```bash
docker compose run --rm --no-deps worker feed-check 2026-12-28 0022600400
```

Exit code 0 means both replies were readable. Check these against the raw text and nba.com:

1. **During a game:** `gameStatus` is 2, `gameClock` looks like `PT07M38.00S`, and `period` is the one being played.
2. **At halftime and between quarters:** the clock reads `0:00`. The documentation doesn't show what the feed sends then.
3. **Quarters:** does `scoreboardv3` include `homeTeam.periods`? Its documentation doesn't list it. If it does, the separate game requests stop by themselves.
4. **Overtime final:** `periods` in `boxscoresummaryv3` goes past 4 and adds up to the score.
5. **Neutral site:** `isNeutral` is true for a Cup semifinal or a game abroad, and false for a home game.
6. **Tip times:** `gameTimeUTC` is right, and a game without a time has the status `TBD`.
7. **Postponed game:** the status starts with `PPD`, `Postponed` or `Cancel`.
8. **Date:** `scoreboard.gameDate` equals the date asked for.

Then set `NBA_LIVE_FEED=true` in `.env` and restart `api` and `worker`. Set it back to `false` to turn the feed off.
