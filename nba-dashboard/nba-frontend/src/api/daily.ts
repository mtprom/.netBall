import type { Paper, Story } from "../types/daily"

type Lead = { headline: string; result: string; gameId: string; points: number | null; teammates: number | null }

/** A version 1 synthetic example, kept for the offline replay tests and the demo page. */
export type Edition = { edition: string; reconstructed?: boolean; gameDate: string; tagline?: string | null } & (
  | { lead: Lead; reason?: never; results?: never }
  | { lead: null; reason: string; results: string[] }
)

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
function instant(value: unknown) {
  check(text(value) && date(value.slice(0, 10))
    && /^.{10}T[0-2]\d:[0-5]\d:[0-5]\d(\.\d+)?(Z|[+-]\d\d:\d\d)$/.test(value)
    && Number.isFinite(Date.parse(value)))
  return Date.parse(value)
}

function resultRow(row: unknown, snapshot: string) {
  record(row)
  check(row.snapshotId === snapshot && row.proofStatus === "verified" && text(row.gameId))
  check(text(row.home) && text(row.away) && count(row.homePoints) && count(row.awayPoints)
    && row.homePoints !== row.awayPoints && count(row.homeTeamId) && count(row.awayTeamId)
    && row.homeTeamId !== row.awayTeamId)
  return {
    gameId: row.gameId, homeId: row.homeTeamId, awayId: row.awayTeamId,
    home: row.homePoints, away: row.awayPoints,
    result: `${row.away} ${row.awayPoints} · ${row.home} ${row.homePoints}`,
  }
}

function storyRow(story: unknown, scores: ReturnType<typeof resultRow>[], snapshot: string): Lead {
  record(story)
  const { claim, headline } = story
  record(claim)
  check(text(story.storyId) && text(story.revisionId) && text(headline) && text(claim.claimId)
    && text(claim.proofFingerprint) && claim.proofStatus === "verified" && claim.unit === "points")
  const e = claim.evidence
  record(e)
  const score = scores.find(s => s.gameId === e.gameId)
  check(score && e.snapshotId === snapshot && (e.teamId === score.homeId || e.teamId === score.awayId))
  const home = e.teamId === score.homeId
  check(e.teamPoints === (home ? score.home : score.away))
  const { playerPoints: points, teammatePoints: teammates } = e
  if (claim.predicate === "finish") {
    check(e.playerId === null && points === null && teammates === null && claim.value === 1
      && (home ? score.home - score.away : score.away - score.home) === 1)
  } else {
    check(count(e.playerId) && count(points) && count(teammates) && claim.value === points
      && points + teammates === e.teamPoints)
    check((claim.predicate === "share" && points > teammates) || claim.predicate === "scoring")
  }
  return { headline, gameId: score.gameId, result: score.result, points, teammates }
}

// V1 is a synthetic reconstruction only. Keep it out of the public file path.
function reconstruction(data: Record<string, unknown>): Edition {
  const { editionDate: edition, providerDate: gameDate, source, rules } = data
  check(data.schemaVersion === 1 && data.synthetic === true && data.kind === "reconstructed"
    && data.publishedAt === null && text(data.editionId) && text(data.revisionId) && data.revision === 1 && data.previousRevisionId === null
    && data.league === "NBA" && data.competition === "regularSeason" && text(data.season)
    && data.timeZone === "America/Chicago" && date(edition) && date(gameDate)
    && Date.parse(edition) - Date.parse(gameDate) === 86400000)
  const cutoff = instant(data.cutoff)
  const chicago = new Intl.DateTimeFormat("sv-SE", {
    timeZone: data.timeZone, year: "numeric", month: "2-digit", day: "2-digit",
    hourCycle: "h23", hour: "2-digit", minute: "2-digit", second: "2-digit",
  })
  const parts = Object.fromEntries(chicago.formatToParts(cutoff).map(p => [p.type, p.value]))
  check([parts.year, parts.month, parts.day].join("-") === edition
    && [parts.hour, parts.minute, parts.second].join(":") === "07:00:00" && cutoff % 1000 === 0)
  record(source)
  record(rules)
  const snapshot = source.snapshotId
  check(text(snapshot) && source.provider === "DeskDemo" && text(source.version) && source.rights === "synthetic"
    && instant(source.retrievedAt) <= cutoff
    && (source.availableAt === null || instant(source.availableAt) <= cutoff))
  check(text(rules.coverage) && text(rules.ranking) && text(rules.claims) && text(rules.rendering) && count(rules.seed))
  check(Array.isArray(data.results) && data.results.length > 0 && Array.isArray(data.stories))
  const scores = data.results.map(row => resultRow(row, snapshot))
  check(new Set(scores.map(r => r.gameId)).size === scores.length)

  const limited = data.status === "limited"
  check(Array.isArray(data.coverage))
  const fields = new Map<string, number>()
  for (const row of data.coverage) {
    record(row)
    check(text(row.field) && !fields.has(row.field) && count(row.expected) && row.expected > 0
      && count(row.observed) && Array.isArray(row.gaps) && row.expected - row.observed === row.gaps.length)
    const missing = limited && row.field === "advancedRow"
    check(missing ? row.gaps.length > 0 && row.verifiedFrom === null
      : row.gaps.length === 0 && row.verifiedFrom === gameDate)
    for (const gap of row.gaps) {
      record(gap)
      check(gap.state === "unknown" && count(gap.playerId) && scores.some(s =>
        s.gameId === gap.gameId && (gap.teamId === s.homeId || gap.teamId === s.awayId)))
    }
    fields.set(row.field, row.expected)
  }
  check(fields.get("finalScore") === scores.length && fields.has("playerPoints")
    && fields.get("playerPoints") === fields.get("advancedRow"))
  if (limited) {
    check(text(data.reason) && data.stories.length === 0)
    return { edition, gameDate, reconstructed: true, lead: null, reason: data.reason, results: scores.map(s => s.result) }
  }
  check(data.status === "complete" && data.reason === null && data.stories.length > 0)
  const stories = data.stories.map(s => storyRow(s, scores, snapshot))
  return { edition, gameDate, reconstructed: true, lead: stories[0] }
}

export function readDaily(data: unknown, demo: boolean): Edition {
  record(data)
  check(demo)
  return reconstruction(data)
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
}

/**
 * Reads the edition file the desk publishes (ops/EDITION-FORMAT.md). `source` is what the page may
 * show: "nba" for readers, "fictional" for the demo. A file of the other kind is refused.
 */
export function readPublished(data: unknown, source: "nba" | "fictional", day?: string): Paper {
  record(data)
  const { edition, gameDate, status, schedule, reason, reconstructed, note, stories, finals } = data
  check(data.schemaVersion === 2 && data.source === source && text(data.version))
  check(date(edition) && date(gameDate) && Date.parse(edition) - Date.parse(gameDate) === 864e5 && (day === undefined || edition === day))
  check((status === "complete" || status === "limited")
    && (schedule === "played" || schedule === "confirmedEmpty" || schedule === "unconfirmed"))
  check((reason === null || text(reason)) && (note === null || text(note)) && typeof reconstructed === "boolean")
  check(Array.isArray(stories) && list(finals))
  for (const story of stories) published(story, gameDate)
  const ids = stories.map(story => story.id)
  check(new Set(ids).size === ids.length && stories.every(story => story.related.every((other: string) => other !== story.id && ids.includes(other))))
  // The states cannot contradict each other. Only a missing schedule is limited without a reason.
  check(status === "limited" ? stories.length === 0 && (schedule === "unconfirmed" || reason !== null)
    : reason === null && schedule !== "unconfirmed")
  check(schedule === "played" || (stories.length === 0 && finals.length === 0))
  return { edition, gameDate, status, schedule, reason, reconstructed, note, stories, finals }
}
