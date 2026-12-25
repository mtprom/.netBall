import { TEAM_INFO } from "../../data/teams"
import { formatDay } from "../../lib/format"
import type { Result } from "../../types/daily"

export const abbr = (id: number) => TEAM_INFO[id]?.abbreviation ?? "NBA"
export const overtime = (count: number | null) => (!count ? "" : count === 1 ? "OT" : `${count}OT`)
export const finalLabel = (game: Result) => ["Final", overtime(game.overtimes)].filter(Boolean).join(" / ")

/** The same game from one team's side. */
export function forTeam(game: Result, teamId: number) {
  const home = game.homeTeamId === teamId
  const scored = home ? game.homeScore : game.visitorScore
  const allowed = home ? game.visitorScore : game.homeScore
  return { home, opponentId: home ? game.visitorTeamId : game.homeTeamId, scored, allowed, won: scored > allowed }
}

export function winnerLine(game: Result) {
  const homeWon = game.homeScore > game.visitorScore
  const winner = TEAM_INFO[homeWon ? game.homeTeamId : game.visitorTeamId]?.fullName ?? "The winner"
  const extra = game.overtimes ? ` in ${game.overtimes === 1 ? "overtime" : `${game.overtimes} overtimes`}` : ""
  return `${winner} won by ${Math.abs(game.homeScore - game.visitorScore)}${extra}.`
}

export const matchLine = (game: Result) =>
  `${formatDay(game.gameDate, { month: "short", day: "numeric" })}, ${abbr(game.visitorTeamId)} ${game.visitorScore} at ${abbr(game.homeTeamId)} ${game.homeScore}`
