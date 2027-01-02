# Published edition format, version 2

One file per morning at `/editions/YYYY-MM-DD.json`, written once by the desk and read by the Daily page and the Reading Room. The C# records are in [PublishedEdition.cs](../NbaDashboard.Core/Editorial/PublishedEdition.cs), the writer is `EditionStore.Public` in [EditionStore.cs](../NbaDashboard.Worker/Desk/EditionStore.cs), and the reader is `readPublished` in [daily.ts](../nba-frontend/src/api/daily.ts). After checking, the reader returns the page's own `Paper` type from [types/daily.ts](../nba-frontend/src/types/daily.ts), so a page needs no mapping.

## Edition

| Field | Meaning |
| --- | --- |
| `schemaVersion` | `2` |
| `source` | `nba` or `fictional`. Required. Public pages accept only `nba` and the demo accepts only `fictional`. |
| `edition`, `gameDate` | The paper's date, and the day before it |
| `version` | Names the shortlist an editor chose from |
| `status`, `schedule`, `reason` | See the states below |
| `reconstructed` | True when rebuilt later from stored games |
| `note` | A sentence naming any game postponed or canceled that night, or saying that season stories couldn’t be checked, or null. Print it with any edition. |
| `stories` | The lead first, then up to two more |
| `onThisDay` | One story from the same month and day in an earlier year, or null. It can come with any state. Its `game.gameDate` is that game's own date and its `related` is empty. |
| `readingRoom` | Remaining shortlisted stories in rank order, including demotions, with current headline and intro edits. Older schema 2 files omit this array. Treat absence as empty. |
| `teamStories` | One story for each team that played and isn't featured in `stories` or `readingRoom`, for a reader who follows that team. Null unless the edition is `complete` and `played`. |
| `finals` | Score lines the scoreboard and the stored game agree on, such as `MIN 123 · SAS 126`, visitor first |

## States

| Morning | `status` | `schedule` | `stories` | `reason` | Runs from |
| --- | --- | --- | --- | --- | --- |
| Stories | complete | played | 1 to 3 | null | 7:00 |
| No games | complete | confirmedEmpty | none | null | 7:00 |
| Nothing qualified | complete | played | none | null | 8:30 |
| Box scores missing or wrong, a game not final, or every game called off | limited | played | none | why, in plain words | 8:30 |
| Schedule not verified | limited | unconfirmed | none | null | 8:30 |

`complete` means every game that was played passed the checks. A postponed or canceled game is left out and named in `note`, and the finished games can still carry a lead. The desk goes by the scoreboard’s status text (`PPD`, `Postponed` or `Canceled`). A game that is unfinished for any other reason still limits the edition.

A published file never changes, so an edition without stories waits for the last call in case the facts arrive. An editor's hold stops every state. A quiet day needs three things: an empty scoreboard, a league schedule (`scheduleleaguev2`) that lists games before and after that day but none on it (after the season, one that ends with a Finals game), and no stored game for the date. The schedule request has only been tested with made-up responses. If it doesn’t answer as expected, the edition is `unconfirmed`, never a quiet day. If the scoreboard fails or comes back empty, the desk keeps the current draft and tries again. With no draft yet, it saves one without stories, so an editor can hold it. The last call builds the saved draft again from the stored games. If a claim or a final no longer matches, a limited edition runs with the finals that still do.

## Team editions

A reader can choose a team on the Daily page. The choice is kept in that browser, and the regular paper is the default. The page then leads with the team's story from `stories`, then `readingRoom`, then `teamStories`, and the regular stories follow.

The desk picks each team's story with the paper's own rules. A team without a qualifying story gets a `report`: its leading scorer and the result, from the checked box score. If players share the lead, the headline gives only the result. An editor's choice of lead doesn't change these.

In a complete edition a team in neither list didn't play, and the page says so above the regular paper. When `teamStories` is null on a night with games, or the file is from before team editions, a missing team proves nothing. The page then says only that the edition has no story for that team, with the final score if it has one.

## Story

| Field | Meaning |
| --- | --- |
| `id` | `DATE-GAME-ANGLE-SUBJECT`. It stays the same when an editor changes the lead. |
| `headline`, `deck`, `body` | The headline, a summary, and more paragraphs. An editor's tagline replaces the lead's deck, and the summary then opens the body. `body` can be empty. |
| `place` | The featured team's city, or empty |
| `game` | The final, with team IDs, scores and overtimes. Null when stored minutes can't prove the number of overtimes. Print `resultText` then. |
| `figure`, `split` | The number on the poster, such as points, steals or straight wins, and the player's points against the rest of the team |
| `art` | Set for career highs (with every score of the career), season highs, slumps and streaks: `breakout`, `drop` or `run`, with every score this season, oldest first |
| `evidence` | A titled table. `strong` is the column to emphasize, counted from zero. |
| `related` | IDs of stories here that share a game or team |
| `sources` | Sentences to print with the evidence |
| `lastTime` | A sentence naming the most recent earlier regular-season game like this one, or null. Files from before this field existed don't have it. See [Last time this happened](README.md#last-time-this-happened). |

Text comes from fixed sentences filled with checked numbers. They live in [MorningPaper](../NbaDashboard.Core/Editorial/MorningPaper.cs) and [StoryArticle](../NbaDashboard.Core/Editorial/StoryArticle.cs). A sentence without support is left out. Rebounds and assists appear only in `lastTime`, which checks them against the season logs.

The reader refuses a file whose states contradict each other, whose chart doesn't end on the story's number, or whose links and table rows don't line up. It can't tell whether a sentence is true.

Earlier files without a `schemaVersion` no longer open. None is known to have been published. To replace one, rebuild it with `desk replay`.
