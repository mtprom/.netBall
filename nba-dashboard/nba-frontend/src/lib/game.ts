import { TEAM_INFO } from "../data/teams"
import type { BoxLine, GameDetail } from "../types/game"
import { surname } from "./form"
import { plural } from "./format"

/**
 * `late` means the tip time has passed without a score. `delayed` means the last score is too
 * old to call live. `unconfirmed` is the current feed's "In Progress" at 0–0.
 */
export type Stage = "scheduled" | "tbd" | "late" | "unconfirmed" | "postponed" | "live" | "delayed" | "final"

const FRESH = 5 * 6e4
const TIP_GRACE = 15 * 6e4

export function stageOf(game: GameDetail, now = Date.now()): Stage {
  if (game.status === "Postponed") return "postponed"
  if (game.status === "Final") return "final"
  if (game.status === "In Progress") {
    if (game.updatedAt && now - Date.parse(game.updatedAt) <= FRESH) return "live"
    return (game.homeScore ?? 0) + (game.visitorScore ?? 0) > 0 ? "delayed" : "unconfirmed"
  }
  if (!game.tipoff) return "tbd"
  return now - Date.parse(game.tipoff) > TIP_GRACE ? "late" : "scheduled"
}

const NTH = ["first", "second", "third", "fourth"]
export const periodName = (i: number) => (i < 4 ? `${NTH[i]} quarter` : i === 4 ? "overtime" : `${NTH[i - 4] ?? `${i - 3}th`} overtime`)
export const periodShort = (i: number) => (i < 4 ? `Q${i + 1}` : i === 4 ? "OT" : `${i - 3}OT`)

const nick = (id: number) => TEAM_INFO[id]?.name ?? "Team"
const sum = (values: number[]) => values.reduce((total, value) => total + value, 0)

/** Points by period, visitor then home. `done` counts the finished periods. */
export type Periods = { rows: [number[], number[]]; done: number }

/**
 * Null when no periods were sent. "mismatch" when they do not add up to the score, or when an
 * overtime follows a period that was not tied. Neither kind is ever printed.
 */
export function periodsOf(game: GameDetail): Periods | "mismatch" | null {
  const { visitorPeriods: away, homePeriods: home } = game
  if (!away.length && !home.length) return null
  const over = game.status === "Final"
  if (away.length !== home.length || sum(away) !== game.visitorScore || sum(home) !== game.homeScore) return "mismatch"
  if (over && away.length < 4) return "mismatch"
  for (let i = 4; i < away.length; i++) if (sum(away.slice(0, i)) !== sum(home.slice(0, i))) return "mismatch"
  const finished = over || /^0?0:00(\.0+)?$/.test(game.clock ?? "")
  return { rows: [away, home], done: finished ? away.length : away.length - 1 }
}

/** "End of Q3", "Halftime" or "Q4 7:38". Only for a score that is still fresh. */
export function clockText(game: GameDetail): string | null {
  if (!game.period) return null
  const short = periodShort(game.period - 1)
  if (/^0?0:00(\.0+)?$/.test(game.clock ?? "")) return game.period === 2 ? "Halftime" : `End of ${short}`
  return game.clock ? `${short} ${game.clock}` : short
}

const a = (n: number) => `${/^(8|11|18)/.test(String(n)) && !/^(11|18)\d/.test(String(n)) ? "an" : "a"} ${n}`

/** The finished period that moved the margin most. The earliest wins a tie. */
export function largestSwing({ rows: [away, home], done }: Periods): number | null {
  let best = 0, at: number | null = null
  for (let i = 0; i < done; i++) {
    const size = Math.abs(home[i] - away[i])
    if (size > best) { best = size; at = i }
  }
  return at
}

export function swingText(game: GameDetail, periods: Periods): string | null {
  const at = largestSwing(periods)
  if (at === null) return null
  const [away, home] = periods.rows
  const homeWon = home[at] > away[at]
  const [own, other] = homeWon ? [home, away] : [away, home]
  const before = sum(own.slice(0, at)) - sum(other.slice(0, at)), after = before + own[at] - other[at]
  const change = at === 0 ? `led by ${after} after it`
    : before > 0 ? `stretched ${a(before)}-point lead to ${after}`
    : before === 0 ? `went from level to ${after} ahead`
    : after > 0 ? `turned ${a(-before)}-point deficit into ${a(after)}-point lead`
    : after === 0 ? `erased ${a(-before)}-point deficit`
    : `cut ${a(-before)}-point deficit to ${-after}`
  return `The ${nick(homeWon ? game.homeTeamId : game.visitorTeamId)} won ${at === 4 ? "" : "the "}${periodName(at)} ${own[at]}–${other[at]} and ${change}.`
}

/** What one finished period did to the score. */
export function periodNote(game: GameDetail, { rows: [away, home] }: Periods, at: number): { title: string; text: string } {
  const name = periodName(at), over = game.status === "Final" && at === away.length - 1
  const homeWon = home[at] > away[at], even = home[at] === away[at]
  const [winner, loser] = homeWon ? [game.homeTeamId, game.visitorTeamId] : [game.visitorTeamId, game.homeTeamId]
  const first = even ? `Each team scored ${home[at]}.` : `The ${nick(winner)} outscored the ${nick(loser)} ${Math.max(home[at], away[at])}–${Math.min(home[at], away[at])}.`
  const [v, h] = [sum(away.slice(0, at + 1)), sum(home.slice(0, at + 1))]
  const when = ["after one quarter", "at halftime", "going into the fourth"][at] ?? "at the end of it"
  const leader = nick(h > v ? game.homeTeamId : game.visitorTeamId), score = `${Math.max(v, h)}–${Math.min(v, h)}`
  const second = over ? `The ${leader} won ${score}.`
    : v !== h ? `The ${leader} led ${score} ${when}.`
    : at >= 3 ? `That left it ${score} and forced ${at === 3 ? "overtime" : "another overtime"}.`
    : `It was ${score} ${when}.`
  return { title: even ? `An even ${name}` : `The ${nick(winner)} take ${at === 4 ? "" : "the "}${name}`, text: `${first} ${second}` }
}

/** Players who took part, most minutes first. */
export const appeared = (players: BoxLine[]) => players.filter(player => player.minutes > 0).sort((x, y) => y.minutes - x.minutes)

/** A box score counts as complete only when its players' points add up to the team's score. */
export function boxState(players: BoxLine[], score: number | null): "none" | "partial" | "complete" {
  if (!players.some(player => player.minutes > 0)) return "none"
  return sum(players.map(player => player.points)) === score ? "complete" : "partial"
}

/** Everyone who shares the team's highest total. Empty unless the box score is complete. */
export function topScorers(players: BoxLine[], score: number | null): BoxLine[] {
  if (boxState(players, score) !== "complete") return []
  const best = Math.max(...players.map(player => player.points))
  return best > 0 ? players.filter(player => player.points === best) : []
}

const list = (parts: string[]) => (parts.length < 2 ? parts.join("") : `${parts.slice(0, -1).join(", ")} and ${parts[parts.length - 1]}`)

/** Blocks and steals join the line at three or more. */
export function lineText(player: BoxLine): string {
  return list([
    plural(player.points, "point"),
    ...(player.rebounds ? [plural(player.rebounds, "rebound")] : []),
    ...(player.assists ? [plural(player.assists, "assist")] : []),
    ...(player.steals >= 3 ? [plural(player.steals, "steal")] : []),
    ...(player.blocks >= 3 ? [plural(player.blocks, "block")] : []),
  ])
}

export function leaderText(teamId: number, leaders: BoxLine[], over: boolean): string | null {
  if (!leaders.length) return null
  if (leaders.length > 1) return `${list(leaders.map(player => surname(player.playerName)))} ${over ? "each scored" : "each have"} ${leaders[0].points} for the ${nick(teamId)}.`
  return `${surname(leaders[0].playerName)} ${over ? "led" : "leads"} the ${nick(teamId)} with ${lineText(leaders[0])}.`
}

/** A headline that states the score and nothing more. Null before the game starts. */
export function scoreHeadline(game: GameDetail, stage: Stage): string | null {
  if (game.homeScore === null || game.visitorScore === null || !["live", "delayed", "final"].includes(stage)) return null
  const gap = Math.abs(game.homeScore - game.visitorScore)
  const leader = nick(game.homeScore > game.visitorScore ? game.homeTeamId : game.visitorTeamId)
  if (stage === "final") {
    const extra = (game.overtimes ?? 0) > 0 || Math.max(game.homePeriods.length, game.visitorPeriods.length) > 4 && periodsOf(game) !== "mismatch"
    return gap ? `The ${leader} win by ${gap}${extra ? " in overtime" : ""}` : "The final score is still being checked"
  }
  const last = stage === "delayed" ? " at last check" : ""
  return gap === 0 ? `Level at ${game.homeScore}${last}` : `The ${leader} ${last ? "led" : "lead"} by ${gap}${last}`
}
