import { TEAM_INFO } from "../data/teams"
import type { StandingsEntry, Team, UpcomingGame } from "../types"

/**
 * `unconfirmed` covers a gap in the current feed: a game without a published tip time, a
 * postponement and a game that has just started all arrive as "In Progress" at 0–0.
 */
export type Phase = "scheduled" | "tbd" | "started" | "unconfirmed" | "final" | "postponed"

const instant = (date: string) => new Date(/Z|[+-]\d\d:\d\d$/.test(date) ? date : `${date}Z`)
const easternClock = new Intl.DateTimeFormat("en-GB", { timeZone: "America/New_York", hour: "2-digit", minute: "2-digit", hourCycle: "h23" })
const easternDay = new Intl.DateTimeFormat("sv-SE", { timeZone: "America/New_York" })
const centralClock = new Intl.DateTimeFormat("en-US", { timeZone: "America/Chicago", hour: "numeric", minute: "2-digit" })

/** The tipoff instant, or null when the feed has none. Midnight Eastern is the current feed's marker for that. */
export function tipInstant({ game }: UpcomingGame): Date | null {
  const value = game.tipoff === undefined ? game.date : game.tipoff
  if (value === null) return null
  const at = instant(value)
  if (Number.isNaN(at.getTime()) || (game.tipoff === undefined && easternClock.format(at) === "00:00")) return null
  return at
}

/** The league schedules by Eastern date, so a late game belongs to the day it tips there. */
export function slateDay({ game }: UpcomingGame): string | null {
  const at = instant(game.date)
  return Number.isNaN(at.getTime()) ? null : easternDay.format(at)
}
export const easternToday = (now = new Date()) => easternDay.format(now)

export function phaseOf(entry: UpcomingGame): Phase {
  const { game } = entry
  if (game.status === "Postponed") return "postponed"
  if (game.status === "Final") return "final"
  if (game.status === "In Progress") return game.homeScore + game.visitorScore > 0 ? "started" : "unconfirmed"
  return tipInstant(entry) ? "scheduled" : "tbd"
}

export const centralTime = (at: Date) => centralClock.format(at).replace("\u202f", " ")

/** Central time as "6:00 PM", or null when no time is known. */
export function tipoff(entry: UpcomingGame): string | null {
  const at = tipInstant(entry)
  return at && centralTime(at)
}

/** What a reader needs to know about when the game is played. */
export function whenText(entry: UpcomingGame): string {
  const phase = phaseOf(entry)
  if (phase === "scheduled") return `${tipoff(entry)} CT`
  return { tbd: "Time to be set", started: "Under way", unconfirmed: "Status not confirmed", final: "Final", postponed: "Postponed" }[phase]
}

// Games that started have lost their tip time in the current feed. They tipped first, so they lead.
const PLACE: Record<Phase, number> = { final: 0, started: 1, scheduled: 2, unconfirmed: 3, tbd: 4, postponed: 5 }

/** Tip order, then games without a time, then postponements. */
export function inTipOrder(games: UpcomingGame[]): UpcomingGame[] {
  const key = (entry: UpcomingGame) => {
    const phase = phaseOf(entry), at = tipInstant(entry)
    return at && phase !== "postponed" ? [2, at.getTime()] : [PLACE[phase], 0]
  }
  return games.map(entry => ({ entry, key: key(entry) }))
    .sort((a, b) => a.key[0] - b.key[0] || a.key[1] - b.key[1])
    .map(({ entry }) => entry)
}

/** The best combined record among games that are still on. */
export function featured(games: UpcomingGame[], standings: StandingsEntry[]): UpcomingGame | null {
  const rate = (id: number) => standings.find(row => row.team.id === id)?.winPct ?? 0
  const strength = ({ game }: UpcomingGame) => rate(game.homeTeamId) + rate(game.visitorTeamId)
  const on = games.filter(entry => phaseOf(entry) !== "postponed")
  return [...(on.length ? on : games)].sort((a, b) => strength(b) - strength(a))[0] ?? null
}

/** Names come from the site's own list. The feed's names cover special events such as an all-star game. */
export const nickname = (team: Team) => TEAM_INFO[team.id]?.name ?? (team.name || "Team")
export const shortName = (team: Team) => TEAM_INFO[team.id]?.abbreviation ?? (team.abbreviation || nickname(team))
export const longName = (team: Team) => TEAM_INFO[team.id]?.fullName ?? (team.fullName || nickname(team))

/** Full days off before the slate. Zero means the team played the night before. */
export function daysOff(lastPlayed: string | null | undefined, day: string | null): number | null {
  if (!lastPlayed || !day) return null
  const days = Math.round((Date.parse(day) - Date.parse(lastPlayed.slice(0, 10))) / 864e5) - 1
  return days >= 0 ? days : null
}

export function streakOf(streak: string | undefined): { won: boolean; length: number } | null {
  const match = streak?.trim().match(/^([WL])\s*(\d+)$/i)
  return match && Number(match[2]) > 0 ? { won: match[1].toUpperCase() === "W", length: Number(match[2]) } : null
}

const ordinal = (n: number) => `${n}${["th", "st", "nd", "rd"][n % 100 > 10 && n % 100 < 14 ? 0 : n % 10] ?? "th"}`

type Side = { team: Team; row?: StandingsEntry; off: number | null }

/** States records, long streaks and rest in plain sentences. It makes no prediction and ranks nothing. */
export function previewFacts(sides: [Side, Side]): string[] {
  const facts: string[] = []
  const ranked = sides.filter(side => side.row && side.row.wins + side.row.losses > 0)
  if (ranked.length) {
    facts.push(`${ranked.map(({ team, row }, i) => {
      const place = row!.confRank > 0 && row!.conference ? `, ${ordinal(row!.confRank)} in the ${row!.conference}` : ""
      return `${i ? "the" : "The"} ${nickname(team)} are ${row!.wins}–${row!.losses}${place}`
    }).join(", and ")}.`)
  }
  for (const { team, row } of sides) {
    const run = streakOf(row?.streak)
    if (run && run.length >= 3) facts.push(`The ${nickname(team)} have ${run.won ? "won" : "lost"} ${run.length} straight.`)
  }
  const tired = sides.filter(side => side.off === 0)
  if (tired.length === 2) facts.push("Both teams played the night before.")
  else if (tired.length === 1) facts.push(`The ${nickname(tired[0].team)} played the night before.`)
  return facts
}
