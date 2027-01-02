import type { Paper, Story } from "../types/daily"

function check(ok: unknown): asserts ok {
  if (!ok) throw new Error("Invalid Daily edition")
}
function record(value: unknown): asserts value is Record<string, unknown> {
  check(value && typeof value === "object" && !Array.isArray(value))
}
function text(value: unknown): value is string {
  return typeof value === "string" && value.trim().length > 0
}
function count(value: unknown): value is number {
  return typeof value === "number" && Number.isSafeInteger(value) && value >= 0
}
function date(value: unknown): value is string {
  return text(value) && /^\d{4}-\d\d-\d\d$/.test(value) && Number.isFinite(Date.parse(value))
    && new Date(value).toISOString().slice(0, 10) === value
}
const id = (value: unknown) => count(value) && value > 0
const list = (value: unknown): value is string[] => Array.isArray(value) && value.every(text)

function gameRow(game: unknown, gameId: string, gameDate: string) {
  record(game)
  check(game.id === gameId && game.gameDate === gameDate && game.status === "Final" && count(game.overtimes)
    && id(game.homeTeamId) && id(game.visitorTeamId) && game.homeTeamId !== game.visitorTeamId
    && count(game.homeScore) && count(game.visitorScore) && game.homeScore !== game.visitorScore)
}

function evidence(table: unknown) {
  record(table)
  const { columns, rows, strong } = table
  check(text(table.title) && text(table.sample) && list(columns) && columns.length > 0 && Array.isArray(rows) && rows.length > 0)
  check(rows.every(row => Array.isArray(row) && row.length === columns.length && row.every(cell => text(cell) || count(cell))))
  check(strong === null || (count(strong) && strong < columns.length))
}

function published(story: unknown, gameDate: string): asserts story is Story {
  record(story)
  const { game, figure, split, art } = story
  check(text(story.id) && typeof story.place === "string" && text(story.headline) && typeof story.deck === "string"
    && list(story.body) && text(story.resultText) && text(story.gameId))
  check([story.teamId, story.playerId].every(value => value === null || id(value))
    && (story.playerName === null || text(story.playerName)) && list(story.related) && list(story.sources))
  if (game !== null) {
    gameRow(game, story.gameId, gameDate)
    record(game)
    check(story.teamId === null || story.teamId === game.homeTeamId || story.teamId === game.visitorTeamId)
  }
  if (figure !== null) {
    record(figure)
    check(text(figure.value) && text(figure.label))
  }
  check(split === null || (Array.isArray(split) && split.length === 2))
  for (const part of split ?? []) {
    record(part)
    check(text(part.label) && count(part.value))
  }
  if (art !== null) {
    record(art)
    // A chart must end on the number the story is about.
    check(["breakout", "drop", "run"].includes(art.graphic as string) && Array.isArray(art.scores) && art.scores.length > 0
      && art.scores.every(count) && figure !== null && String(art.scores[art.scores.length - 1]) === figure.value)
  }
  if (story.evidence !== null) evidence(story.evidence)
  check(story.lastTime === undefined || story.lastTime === null || text(story.lastTime))
}

/**
 * Reads the edition file the desk publishes (ops/EDITION-FORMAT.md). `source` is what the page may
 * show: "nba" for readers, "fictional" for the demo. A file of the other kind is refused.
 */
export function readPublished(data: unknown, source: "nba" | "fictional", day?: string): Paper {
  record(data)
  const { edition, gameDate, status, schedule, reason, reconstructed, note, stories, readingRoom = [], finals, onThisDay = null, teamStories = null } = data
  check(data.schemaVersion === 2 && data.source === source && text(data.version))
  check(date(edition) && date(gameDate) && Date.parse(edition) - Date.parse(gameDate) === 864e5 && (day === undefined || edition === day))
  check((status === "complete" || status === "limited")
    && (schedule === "played" || schedule === "confirmedEmpty" || schedule === "unconfirmed"))
  check((reason === null || text(reason)) && (note === null || text(note)) && typeof reconstructed === "boolean")
  check(Array.isArray(stories) && list(finals))
  check(Array.isArray(readingRoom) && (!readingRoom.length || (stories.length && status === "complete" && schedule === "played")))
  const readStory = (story: unknown) => {
    published(story, gameDate)
    return story
  }
  const front = stories.map(readStory)
  const room = readingRoom.map(readStory)
  const read = [...front, ...room]
  if (onThisDay !== null) {
    record(onThisDay)
    // The game has its own date. Without a game the headline still names the year.
    const played = onThisDay.game === null ? gameDate : (onThisDay.game as Record<string, unknown> | undefined)?.gameDate
    check(date(played) && (onThisDay.game === null || (played.slice(4) === edition.slice(4) && played < edition)))
    published(onThisDay, played)
    check(onThisDay.related.length === 0)
  }
  check(teamStories === null || (Array.isArray(teamStories) && status === "complete" && schedule === "played"))
  const teams = teamStories && teamStories.map((story: unknown) => {
    published(story, gameDate)
    check(story.teamId !== null)
    return story
  })
  check(!teams || new Set(teams.map(story => story.teamId)).size === teams.length)
  const ids = (onThisDay === null ? read : [...read, onThisDay]).map(story => story.id)
  check(!teams || teams.every(story => !ids.includes(story.id) && story.related.every(other => ids.includes(other))))
  check(new Set(ids).size === ids.length && read.every(story => story.related.every(other => other !== story.id && ids.includes(other))))
  // The states cannot contradict each other. Only a missing schedule is limited without a reason.
  check(status === "limited" ? stories.length === 0 && (schedule === "unconfirmed" || reason !== null)
    : reason === null && schedule !== "unconfirmed")
  check(schedule === "played" || (stories.length === 0 && finals.length === 0))
  return { edition, gameDate, status, schedule, reason, reconstructed, note, stories: front, readingRoom: room, finals, onThisDay, teamStories: teams }
}

/** Every story a reader can open, with the one from an earlier year last. */
export const allStories = (paper: Paper) => [
  ...paper.stories, ...paper.readingRoom ?? [], ...paper.onThisDay ? [paper.onThisDay] : [],
]
