// One invented game as another provider might send it: a credit line, no league player ids, no
// averages and no confirmation time. Every name and number is made up. Served alone by the
// `sourced` fixture state, never by the application.
import type { BoxLine, GameDetail } from "../../src/types/game"

// Name, position, MIN, PTS, REB, AST, STL, BLK, TO, FG, FGA, 3P, 3PA, FT, FTA, +/-
type Row = [string, string, ...number[]]
const VISITORS: Row[] = [
  ["Marcus Thibodeau", "Forward", 35, 24, 8, 3, 1, 0, 4, 9, 21, 2, 7, 4, 4, -12],
  ["Goran Šimunović", "Center", 28, 13, 10, 1, 0, 1, 2, 6, 10, 0, 1, 1, 2, -9],
  ["Isaiah Winslow", "Guard", 34, 22, 2, 7, 2, 0, 3, 8, 17, 4, 9, 2, 2, -14],
  ["Andre Castellano", "Guard", 30, 7, 4, 5, 0, 0, 2, 3, 11, 1, 5, 0, 0, -10],
  ["Malik Rasmussen", "Forward", 26, 10, 5, 1, 1, 0, 1, 4, 8, 2, 4, 0, 0, -8],
  ["Quincy Bellamy", "Guard", 24, 11, 1, 4, 1, 0, 1, 4, 9, 1, 4, 2, 2, -6],
  ["Devin Oyelaran", "Forward", 21, 7, 4, 0, 0, 1, 0, 3, 6, 0, 2, 1, 1, -11],
  ["Luka Zieliński", "Center", 18, 6, 6, 0, 0, 1, 1, 2, 3, 0, 0, 2, 4, -7],
  ["Rashad Vasquez", "Guard", 14, 2, 1, 2, 0, 0, 1, 1, 5, 0, 3, 0, 0, -1],
  ["Elijah Marchetti", "Forward", 10, 0, 2, 0, 0, 0, 0, 0, 3, 0, 2, 0, 0, -2],
]
const HOSTS: Row[] = [
  ["Kofi Ashdown", "Forward", 33, 33, 9, 4, 1, 5, 2, 11, 20, 2, 5, 9, 10, 18],
  ["Emil Brightwater", "Center", 29, 15, 11, 2, 0, 2, 1, 6, 9, 0, 0, 3, 4, 14],
  ["Tariq Coleridge", "Guard", 32, 17, 3, 8, 2, 0, 3, 7, 15, 3, 7, 0, 0, 12],
  ["Dante Hargrove Jr.", "Guard", 28, 12, 2, 5, 1, 0, 1, 4, 11, 2, 6, 2, 2, 9],
  ["Jonas O'Dell", "Forward", 27, 7, 6, 1, 0, 0, 1, 3, 8, 1, 4, 0, 0, 3],
  ["Caleb Fontaine", "Guard", 25, 16, 3, 3, 1, 0, 2, 6, 12, 2, 5, 2, 2, 11],
  ["Bruno Lindqvist", "Forward", 22, 9, 5, 1, 0, 0, 0, 4, 7, 1, 3, 0, 1, 6],
  ["Viktor Quarles", "Center", 17, 5, 4, 0, 0, 1, 1, 2, 4, 0, 0, 1, 2, 3],
  ["Amari Nwosu", "Guard", 13, 3, 1, 2, 1, 0, 0, 1, 4, 1, 3, 0, 0, 4],
  ["Felix Underhill", "Forward", 9, 1, 2, 0, 0, 0, 0, 0, 2, 0, 1, 1, 2, 2],
  ["Owen Pemberton", "Center", 5, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, -2],
]

// Without league ids, 0 keeps these names from linking anywhere.
const lines = (rows: Row[]): BoxLine[] => rows.map(([playerName, position, ...n]) => ({
  playerId: 0, playerName, position, jerseyNumber: "",
  minutes: n[0], points: n[1], rebounds: n[2], assists: n[3], steals: n[4], blocks: n[5], turnovers: n[6],
  fieldGoalsMade: n[7], fieldGoalsAttempted: n[8], threePointersMade: n[9], threePointersAttempted: n[10], freeThrowsMade: n[11], freeThrowsAttempted: n[12],
  fieldGoalPct: n[8] ? n[7] / n[8] : 0, threePointPct: n[10] ? n[9] / n[10] : 0, freeThrowPct: n[12] ? n[11] / n[12] : 0, plusMinus: n[13],
}))

export const SOURCED: GameDetail = {
  id: "0099900001", gameDate: "2026-11-18", status: "Final", tipoff: null, arena: "Chicago Arena", neutralSite: false,
  homeTeamId: 1610612741, visitorTeamId: 1610612758, homeScore: 118, visitorScore: 102, period: 4, clock: "0:00",
  homePeriods: [22, 33, 30, 33], visitorPeriods: [27, 24, 31, 20],
  homePlayers: lines(HOSTS), visitorPlayers: lines(VISITORS), pregame: null, updatedAt: null,
  source: "Sample box score, invented for testing",
}
