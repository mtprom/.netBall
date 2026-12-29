import { TEAM_INFO } from "../data/teams"
import type { StandingsEntry } from "../types"
import { longName, nickname } from "./slate"

export type Conference = "East" | "West"
export type Order = "pct" | "wins" | "recent"

/** Seeds that reach the playoffs directly, and the last seed with a play-in place. */
export type Rules = { direct: number; playIn: number | null }

/** The four-team play-in began with 2020–21. The one-off 2020 restart rule is not modelled. */
export const rulesFor = (season: number): Rules | null =>
  season >= 2020 ? { direct: 6, playIn: 10 } : season === 2019 ? null : { direct: 8, playIn: null }

export function conferenceOf(row: StandingsEntry): Conference | null {
  const name = (row.conference || TEAM_INFO[row.team.id]?.conference || "").toLowerCase()
  return name.startsWith("east") ? "East" : name.startsWith("west") ? "West" : null
}

const games = (row: StandingsEntry) => row.wins + row.losses
/** Win rate from wins and losses, because the feed's own figure is rounded. */
export const rateOf = (row: StandingsEntry) => (games(row) ? row.wins / games(row) : 0)
const seed = (row: StandingsEntry) => (row.confRank > 0 ? row.confRank : 99)
const bySeed = (a: StandingsEntry, b: StandingsEntry) => seed(a) - seed(b) || rateOf(b) - rateOf(a) || nickname(a.team).localeCompare(nickname(b.team))

/** Reads "7-3" as wins and losses. */
export function recordOf(text: string | undefined): { wins: number; losses: number } | null {
  const match = text?.trim().match(/^(\d+)\s*[-–]\s*(\d+)$/)
  return match ? { wins: Number(match[1]), losses: Number(match[2]) } : null
}

/** Whether every row carries its last seven results. The current feed only has a last-ten record. */
export const hasLastSeven = (rows: StandingsEntry[]) => rows.length > 0 && rows.every(row => row.lastSeven)

/** The latest day any row runs through. Teams that were off keep an earlier day. */
export const latestDay = (rows: StandingsEntry[]) => rows.map(row => row.through).filter(Boolean).sort().at(-1)

/** Reorders one conference. Each row keeps its official seed, which also settles ties. */
export function inOrder(rows: StandingsEntry[], order: Order): StandingsEntry[] {
  const seven = hasLastSeven(rows)
  const recent = (row: StandingsEntry) => seven ? row.lastSeven!.filter(mark => mark === "W").length : recordOf(row.last10)?.wins ?? -1
  const value = { pct: rateOf, wins: (row: StandingsEntry) => row.wins, recent }[order]
  return [...rows].sort((a, b) => value(b) - value(a) || bySeed(a, b))
}

/** The official first seed. Null when the feed left that row out, so nothing is measured against the wrong team. */
export const leaderOf = (rows: StandingsEntry[]) => rows.find(row => row.confRank === 1) ?? null

/** Games behind. Negative when a team trails on win rate but has the better games count. */
export const gamesBehind = (row: StandingsEntry, leader: StandingsEntry) =>
  (leader.wins - row.wins + row.losses - leader.losses) / 2

export function gapText(row: StandingsEntry, leader: StandingsEntry | null): string {
  if (!leader) return ""
  const gap = gamesBehind(row, leader)
  return gap === 0 ? "–" : gap < 0 ? `+${-gap}` : String(gap)
}

/** Seeds after which a rule is drawn. Empty unless the rows run in unbroken official order from the first seed. */
export function cutsFor(rows: StandingsEntry[], rules: Rules | null): number[] {
  if (!rules || !rows.every((row, i) => row.confRank === i + 1)) return []
  return [rules.direct, rules.playIn].filter((cut): cut is number => cut !== null && cut < rows.length)
}

const record = (row: StandingsEntry) => `${row.wins}–${row.losses}`
const place = (row: StandingsEntry) => longName(row.team).replace(nickname(row.team), "").trim() || nickname(row.team)
const list = (names: string[]) => names.length < 2 ? names.join("") : `${names.slice(0, -1).join(", ")} and ${names[names.length - 1]}`

export type RaceStory = {
  headline: [string, string]
  copy: string
  /** Null when two teams share the story. */
  team: StandingsEntry["team"] | null
  record: string
  caption: string
}

function chase(leader: StandingsEntry, rows: StandingsEntry[]): string {
  const others = rows.filter(row => row !== leader)
  const level = others.filter(row => row.wins === leader.wins && row.losses === leader.losses).sort(bySeed)
  if (level.length) return `The ${list(level.map(row => nickname(row.team)))} have the same record, but the ${nickname(leader.team)} have the top seed.`
  const next = inOrder(others, "pct").at(0)
  if (!next) return ""
  const gap = gamesBehind(next, leader)
  if (gap <= 0) return `The ${nickname(next.team)} are next at ${record(next)}.`
  const back = gap === 0.5 ? "half a game" : gap === 1 ? "one game" : `${gap} games`
  return `The ${nickname(next.team)} are ${gap === 0.5 ? "just " : ""}${back} back.`
}

/** States who leads and by how much. It says nothing about clinching or elimination. */
export function raceStory(rows: StandingsEntry[], conference: Conference | null): RaceStory | null {
  const group = (name: Conference) => rows.filter(row => conferenceOf(row) === name)
  const leaders = (conference ? [conference] : ["East", "West"] as const).map(name => ({ name, rows: group(name), row: leaderOf(group(name)) }))
  // Comparing conferences needs both leaders. A missing one would hand the headline to the wrong team.
  if (leaders.some(({ row }) => !row || games(row) === 0)) return null
  const ranked = leaders.map(leader => ({ ...leader, row: leader.row! })).sort((a, b) => rateOf(b.row) - rateOf(a.row))
  const first = ranked[0], second = ranked.at(1)

  if (second && rateOf(first.row) === rateOf(second.row)) {
    return {
      headline: ["Two teams", "share first."],
      copy: `The ${nickname(first.row.team)} lead the ${first.name} at ${record(first.row)} and the ${nickname(second.row.team)} lead the ${second.name} at ${record(second.row)}.`,
      team: null, record: record(first.row) === record(second.row) ? record(first.row) : rateOf(first.row).toFixed(3).replace(/^0/, ""),
      caption: `${longName(first.row.team)} and ${longName(second.row.team)}`,
    }
  }
  const { row, name } = first
  const shared = first.rows.some(other => other !== row && other.wins === row.wins && other.losses === row.losses)
  const also = second ? ` The ${nickname(second.row.team)} lead the ${second.name} at ${record(second.row)}.` : ""
  return {
    headline: [place(row), shared ? "is level at the top." : conference ? "sets the pace." : "holds first."],
    copy: `The ${nickname(row.team)} lead the ${name} at ${record(row)}. ${chase(row, first.rows)}${also}`.replace(/ {2,}/g, " ").trim(),
    team: row.team, record: record(row), caption: longName(row.team),
  }
}
