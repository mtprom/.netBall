import type { Game, PlayerGameStats, TeamAverages } from "./index"

/** One player's line. Older boxes may lack makes and attempts. */
export interface BoxLine extends PlayerGameStats {
  fieldGoalsMade?: number
  fieldGoalsAttempted?: number
  threePointersMade?: number
  threePointersAttempted?: number
  freeThrowsMade?: number
  freeThrowsAttempted?: number
}

/** Stored final or a preview assembled from the slate or a recent meeting. */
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
  overtimes?: number | null
  /** Points by period, overtimes last, including the period under way. */
  homePeriods: number[]
  visitorPeriods: number[]
  homePlayers: BoxLine[]
  visitorPlayers: BoxLine[]
  /** Both teams' averages entering this game. */
  pregame: TeamAverages[] | null
  /** When the source last confirmed the score, UTC. Null when unknown. */
  updatedAt: string | null
  /** The live feed lists this game but has no score to date yet. The page keeps checking. */
  awaited?: boolean
  /** Printed under the page when the data needs a credit. */
  source?: string
}
