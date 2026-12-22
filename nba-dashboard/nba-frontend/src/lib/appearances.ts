import { TEAM_INFO } from "../data/teams"
import type { PlayerHistoryGame } from "../types/player-history"

export const RECENT_STATS = [
  { value: "points", label: "PTS", title: "Points" },
  { value: "rebounds", label: "REB", title: "Rebounds" },
  { value: "assists", label: "AST", title: "Assists" },
  { value: "blocks", label: "BLK", title: "Blocks" },
] as const
export type RecentStat = (typeof RECENT_STATS)[number]["value"]

export const parseStat = (value: string | null): RecentStat => RECENT_STATS.find(entry => entry.value === value)?.value ?? "points"

/** The latest games a player took part in, newest first. Rows without minutes are not appearances. */
export function latestAppearances(games: PlayerHistoryGame[], size: number): PlayerHistoryGame[] {
  return games.filter(game => game.minutes > 0).sort((a, b) => b.date.localeCompare(a.date)).slice(0, size)
}

export const opponentOf = (game: PlayerHistoryGame) => `${game.isHome ? "" : "@ "}${TEAM_INFO[game.opponentTeamId]?.abbreviation ?? "NBA"}`

/** Average to one decimal, the precision every page prints. Null without games. */
export function perGame(games: PlayerHistoryGame[], stat: RecentStat): number | null {
  if (!games.length) return null
  return Math.round((games.reduce((sum, game) => sum + game[stat], 0) / games.length) * 10) / 10
}
