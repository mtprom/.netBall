export interface Team {
  id: number
  name: string
  fullName: string
  abbreviation: string
  city: string
  conference: string
  division: string
}

export interface Game {
  id: string
  date: string
  status: "Scheduled" | "In Progress" | "Final" | "Postponed"
  homeTeamId: number
  visitorTeamId: number
  homeScore: number
  visitorScore: number
  arena: string
  /** Proposed for the upcoming slate. Null means no time is published. Absent on the current API. */
  tipoff?: string | null
  /** Proposed for the upcoming slate. Absent means the feed does not say. */
  neutralSite?: boolean
}

export interface UpcomingGame {
  game: Game
  homeTeam: Team
  visitorTeam: Team
}

/** One team's regular-season averages from its own games. */
export interface TeamAverages {
  teamId: number
  gamesPlayed: number
  wins: number
  losses: number
  /** Null without a game behind them. */
  points: number | null
  allowed: number | null
  /** Null when no game has a complete box score. */
  rebounds: number | null
  assists: number | null
  /** Games behind rebounds and assists. */
  boxScoreGames: number
  /** Last day played for rest calculations, when confirmed. */
  lastPlayed: string | null
  /** Latest stored final included in these averages. */
  through: string | null
}

export interface PlayerGameStats {
  playerId: number
  playerName: string
  position: string
  jerseyNumber: string
  minutes: number
  points: number
  rebounds: number
  assists: number
  steals: number
  blocks: number
  turnovers: number
  fieldGoalPct: number
  threePointPct: number
  freeThrowPct: number
  plusMinus: number
}

export interface PlayerSeasonAvg {
  playerId: number
  playerName: string
  position: string
  jerseyNumber: string
  gamesPlayed: number
  ptsAvg: number
  rebAvg: number
  astAvg: number
  stlAvg: number
  blkAvg: number
  fgPct: number
  fg3Pct: number
  tsPct: number
}

export interface MatchupGame {
  game: Game
  homeTeam: Team
  visitorTeam: Team
  homePlayerStats: PlayerGameStats[]
  visitorPlayerStats: PlayerGameStats[]
}

export interface MatchupHistory {
  team: Team
  opponent: Team
  games: MatchupGame[]
  teamWins: number
  opponentWins: number
}

export interface StandingsEntry {
  team: Team
  conference: string
  wins: number
  losses: number
  winPct: number
  confRank: number
  divRank: number
  homeRecord: string
  awayRecord: string
  last10: string
  streak: string
  offRating: number
  defRating: number
  netRating: number
  pace: number
  /** Proposed: up to seven latest results, oldest first. Absent on the current API. */
  lastSeven?: ("W" | "L")[]
  /** Proposed: provider date of the latest final counted in this record. */
  through?: string
  /** Proposed: when the snapshot was taken, UTC. */
  updatedAt?: string
}

export interface ScoringJump {
  playerId: number
  playerName: string
  team: Team
  /** Appearances in the recent window. */
  gamesPlayed: number
  /** Earlier appearances this season. */
  baselineGamesPlayed: number
  ptsAvg: number
  baselinePtsAvg: number
  ptsDelta: number
}

export interface ScoringBoard {
  window: number
  /** Provider date of the latest game counted. Null when the feed does not say. */
  through: string | null
  /** How many players had enough appearances. Null when the list was cut before ranking by points. */
  eligible: number | null
  players: ScoringJump[]
}

export interface HotPlayer {
  playerId: number
  playerName: string
  position: string
  jerseyNumber: string
  team: Team
  heatScore: number
  gamesPlayed: number
  ptsAvg: number
  rebAvg: number
  astAvg: number
  fgPct: number
  tsPct: number
  netRating: number
  baselinePtsAvg: number
  baselineRebAvg: number
  baselineAstAvg: number
  baselineFgPct: number
  baselineTsPct: number
  baselineNetRating: number
  ptsDelta: number
  rebDelta: number
  astDelta: number
  fgPctDelta: number
  tsPctDelta: number
  netRatingDelta: number
}

export interface HotTeam {
  team: Team
  heatScore: number
  windowWins: number
  windowLosses: number
  windowWinPct: number
  windowPtsScored: number
  windowPtsAllowed: number
  windowNetRating: number
  baselineWinPct: number
  baselineOffRating: number
  baselineDefRating: number
  baselineNetRating: number
  winPctDelta: number
  scoringDelta: number
  netRatingDelta: number
}

export interface HotPlayersResponse {
  hot: HotPlayer[]
  cold: HotPlayer[]
}

export interface HotTeamsResponse {
  hot: HotTeam[]
  cold: HotTeam[]
}

export interface OutperformingPlayer {
  playerId: number
  playerName: string
  position: string
  jerseyNumber: string
  teamId: number
  vsOpponent: {
    ptsAvg: number
    rebAvg: number
    astAvg: number
    fgPct: number
    gamesPlayed: number
  }
  seasonAvg: {
    ptsAvg: number
    rebAvg: number
    astAvg: number
    fgPct: number
    gamesPlayed: number
  }
  delta: {
    pts: number
    reb: number
    ast: number
    fgPct: number
  }
}
