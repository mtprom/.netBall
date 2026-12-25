export type Lead = {
  headline: string
  result: string
  gameId: string
  points: number | null
  teammates: number | null
  /** Present in files the desk writes. Older files may lack the later ones. */
  angle?: string
  playerId?: number | null
  player?: string | null
  teamId?: number | null
  scores?: number[] | null
}

export type Edition = { edition: string; reconstructed?: boolean; gameDate: string; tagline?: string | null } & (
  | { lead: Lead; briefs?: Lead[]; reason?: never; results?: never }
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

export function readDaily(data: unknown, demo: boolean, today: string): Edition {
  record(data)
  if ("schemaVersion" in data) {
    check(demo)
    return reconstruction(data)
  }
  // Legacy EditionStore public files have no status. Only the demo supplies a draft.
  const { edition, gameDate, lead, tagline, briefs = [], reconstructed = false } = data
  check(demo ? data.synthetic === true && data.status === "published"
    : edition === today && !data.synthetic && !("draft" in data) && !("status" in data))
  check(date(edition) && date(gameDate) && (tagline == null || typeof tagline === "string"))
  check(Array.isArray(briefs) && typeof reconstructed === "boolean")
  return { edition, gameDate, reconstructed, tagline, lead: printed(lead), briefs: briefs.map(printed) }
}

function printed(story: unknown): Lead {
  record(story)
  const { headline, result, gameId, points, teammates } = story
  check(text(headline) && text(result) && text(gameId) && (points === null || count(points))
    && (teammates === null || count(teammates)))
  const { angle, playerId = null, player = null, teamId = null, scores = null } = story
  check((angle === undefined || text(angle)) && (playerId === null || count(playerId))
    && (player === null || text(player)) && (teamId === null || count(teamId)))
  // A chart must end on the score in the headline.
  check(scores === null || (Array.isArray(scores) && scores.every(count) && scores[scores.length - 1] === points))
  return { headline, result, gameId, points, teammates, angle, playerId, player, teamId, scores }
}
