import type { ScoringJump, StandingsEntry } from "../types"
import { streakOf } from "./slate"

export type Mark = "W" | "L"
export type Run = { row: StandingsEntry; length: number; form: Mark[] }

const LIST = 5

/** The largest gains in points per game. Decline and no change are left out. */
export function topJumps(players: ScoringJump[]): ScoringJump[] {
  return players.filter(player => player.ptsDelta > 0)
    .sort((a, b) => b.ptsDelta - a.ptsDelta || b.ptsAvg - a.ptsAvg || a.playerName.localeCompare(b.playerName))
    .slice(0, LIST)
}

/**
 * Up to seven results, oldest first. Without them the streak still proves part of the sequence:
 * its own games, and the opposite result just before it when the team has played longer than that.
 */
export function formOf(row: StandingsEntry): Mark[] {
  if (row.lastSeven) return row.lastSeven.slice(-7)
  const run = streakOf(row.streak)
  if (!run) return []
  const [same, other]: Mark[] = run.won ? ["W", "L"] : ["L", "W"]
  const known = Array<Mark>(run.length).fill(same)
  return (row.wins + row.losses > run.length ? [other, ...known] : known).slice(-7)
}

/** Longest current winning streaks. One win is not a streak. `more` counts the teams left off. */
export function winningRuns(standings: StandingsEntry[]): { runs: Run[]; more: number } {
  const all = standings.flatMap(row => {
    const run = streakOf(row.streak)
    return run?.won && run.length >= 2 ? [{ row, length: run.length, form: formOf(row) }] : []
  }).sort((a, b) => b.length - a.length || b.row.winPct - a.row.winPct || a.row.team.id - b.row.team.id)
  return { runs: all.slice(0, LIST), more: Math.max(0, all.length - LIST) }
}

/** The name a headline uses: "Jaren Jackson Jr." becomes "Jackson". */
export function surname(name: string): string {
  const parts = name.trim().split(/\s+/)
  const last = parts.filter((part, i) => i === 0 || !/^(jr|sr|i{2,3}|iv|v)\.?$/i.test(part))
  return last.length > 1 ? last.slice(1).join(" ") : last[0]
}
