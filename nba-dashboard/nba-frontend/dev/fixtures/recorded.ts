// One real game, for checking the Game Center against actual numbers. Facts only, read
// from ESPN's public box score on December 22, 2026. Served by the `recorded` fixture state,
// never by the application, and never beside the fictional league.
import type { BoxLine, GameDetail } from "../../src/types/game"

// Name, position, MIN, PTS, REB, AST, STL, BLK, TO, FG, FGA, 3P, 3PA, FT, FTA, +/-
type Row = [string, string, ...number[]]
const CELTICS: Row[] = [
  ["Paul George", "Forward", 26, 12, 3, 4, 1, 0, 3, 4, 13, 1, 5, 3, 4, -9],
  ["Jayson Tatum", "Forward", 31, 23, 7, 7, 0, 0, 5, 8, 18, 1, 7, 6, 6, -3],
  ["Neemias Queta", "Center", 21, 12, 6, 0, 0, 0, 2, 6, 7, 0, 0, 0, 0, -23],
  ["Derrick White", "Guard", 27, 14, 5, 5, 1, 0, 1, 5, 9, 2, 3, 2, 2, -12],
  ["Hugo Gonzalez", "Guard", 17, 0, 0, 1, 1, 0, 3, 0, 4, 0, 3, 0, 0, -7],
  ["Sam Hauser", "Forward", 27, 8, 5, 1, 0, 0, 0, 3, 9, 2, 6, 0, 0, -18],
  ["Chris Cenac Jr.", "Forward", 12, 0, 5, 2, 0, 0, 1, 0, 4, 0, 2, 0, 0, -4],
  ["Luka Garza", "Center", 15, 6, 0, 0, 0, 0, 0, 2, 3, 2, 3, 0, 0, 6],
  ["Mike Conley", "Guard", 7, 6, 1, 0, 1, 0, 0, 2, 2, 2, 2, 0, 0, -2],
  ["Payton Pritchard", "Guard", 27, 9, 2, 9, 0, 0, 1, 3, 9, 3, 7, 0, 0, -24],
  ["Ron Harper Jr.", "Guard", 12, 5, 1, 0, 0, 0, 0, 2, 4, 0, 2, 1, 1, -3],
  ["Baylor Scheierman", "Guard", 18, 10, 2, 1, 1, 0, 1, 4, 8, 2, 3, 0, 0, -6],
]
const SPURS: Row[] = [
  ["Julian Champagnie", "Forward", 30, 14, 10, 0, 1, 0, 4, 5, 9, 2, 6, 2, 3, 23],
  ["Victor Wembanyama", "Forward", 31, 40, 10, 3, 2, 7, 1, 13, 23, 1, 5, 13, 15, 21],
  ["De'Aaron Fox", "Guard", 26, 2, 0, 3, 0, 0, 3, 1, 4, 0, 2, 0, 0, -2],
  ["Devin Vassell", "Guard", 23, 8, 2, 3, 0, 1, 0, 2, 7, 2, 5, 2, 2, 2],
  ["Stephon Castle", "Guard", 31, 17, 4, 9, 0, 1, 0, 6, 11, 3, 6, 2, 2, 8],
  ["Harrison Barnes", "Forward", 5, 6, 0, 1, 0, 0, 0, 2, 2, 2, 2, 0, 0, 2],
  ["Keldon Johnson", "Forward", 21, 9, 2, 1, 1, 0, 2, 3, 5, 1, 2, 2, 2, 17],
  ["Carter Bryant", "Forward", 25, 9, 8, 3, 2, 0, 1, 3, 7, 3, 7, 0, 0, 8],
  ["Luke Kornet", "Center", 11, 0, 1, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
  ["Tarris Reed Jr.", "Center", 6, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0],
  ["Jordan McLaughlin", "Guard", 5, 0, 1, 2, 2, 0, 1, 0, 1, 0, 1, 0, 0, 2],
  ["Dylan Harper", "Guard", 27, 21, 5, 6, 1, 0, 1, 9, 15, 3, 5, 0, 0, 24],
]

// League player ids were not in the source, so 0 keeps these names from linking anywhere.
const lines = (rows: Row[]): BoxLine[] => rows.map(([playerName, position, ...n]) => ({
  playerId: 0, playerName, position, jerseyNumber: "",
  minutes: n[0], points: n[1], rebounds: n[2], assists: n[3], steals: n[4], blocks: n[5], turnovers: n[6],
  fieldGoalsMade: n[7], fieldGoalsAttempted: n[8], threePointersMade: n[9], threePointersAttempted: n[10], freeThrowsMade: n[11], freeThrowsAttempted: n[12],
  fieldGoalPct: n[8] ? n[7] / n[8] : 0, threePointPct: n[10] ? n[9] / n[10] : 0, freeThrowPct: n[12] ? n[11] / n[12] : 0, plusMinus: n[13],
}))

export const RECORDED: GameDetail = {
  // A made-up id: the source uses its own numbering.
  id: "0099900001", gameDate: "2026-11-29", status: "Final", tipoff: null, arena: "Frost Bank Center", neutralSite: false,
  homeTeamId: 1610612759, visitorTeamId: 1610612738, homeScore: 126, visitorScore: 105, period: 4, clock: "0:00",
  homePeriods: [24, 36, 34, 32], visitorPeriods: [28, 31, 29, 17],
  homePlayers: lines(SPURS), visitorPlayers: lines(CELTICS), pregame: null, updatedAt: null,
  source: "ESPN box score, read December 22, 2026",
}
