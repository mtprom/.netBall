import type { Game, PlayerGameStats, TeamAverages } from "./index"

/** One player's line. Makes and attempts are proposed; the current API sends rates only. */
export interface BoxLine extends PlayerGameStats {
  fieldGoalsMade?: number
  fieldGoalsAttempted?: number
  threePointersMade?: number
  threePointersAttempted?: number
  freeThrowsMade?: number
  freeThrowsAttempted?: number
}

/**
 * Proposed: `GET /api/games/{id}`. The same shape is filled from the slate or from a team's
 * recent meetings while that endpoint is missing, with nulls and empty lists for what they lack.
 */
export interface GameDetail {
  id: string
  /** Provider game date, not the tipoff instant. */
  gameDate: string
  status: Game["status"]
  /** UTC. Null when none is published. */
  tipoff: string | null
  arena: string
  /** Null when the source does not say. */
  neutralSite: boolean | null
  homeTeamId: number
  visitorTeamId: number
  /** Null before the game starts. */
  homeScore: number | null
  visitorScore: number | null
  /** The period being played, or the one just finished when the clock reads 0:00. */
  period: number | null
  clock: string | null
  /** Points by period, overtimes last, including the period under way. */
  homePeriods: number[]
  visitorPeriods: number[]
  homePlayers: BoxLine[]
  visitorPlayers: BoxLine[]
  /** Both teams' averages entering this game. */
  pregame: TeamAverages[] | null
  /** When the source last confirmed the score, UTC. Null when unknown. */
  updatedAt: string | null
  /** Printed under the page when the data needs a credit. */
  source?: string
}
