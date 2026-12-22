import type { HeatmapCell, SeasonStatDatum } from "../types/history"

/** Calendar months in the order a season reaches them. */
const SEASON_ORDER = [10, 11, 12, 1, 2, 3, 4, 5, 6, 7, 8, 9]
const USUAL = [10, 11, 12, 1, 2, 3, 4]
/** A month needs this many games to be called the best. */
export const BEST_MINIMUM = 5

export const played = (cell: HeatmapCell | undefined): cell is HeatmapCell => !!cell && cell.wins + cell.losses > 0
export const rateOf = (cell: { wins: number; losses: number }) => cell.wins / (cell.wins + cell.losses)

/** October to April, plus any other month that holds games. */
export function monthColumns(cells: HeatmapCell[]): number[] {
  const extra = new Set(cells.filter(played).map(cell => cell.month))
  return SEASON_ORDER.filter(month => USUAL.includes(month) || extra.has(month))
}

export const calendarYear = (season: number, month: number) => (month >= 10 ? season : season + 1)
export const monthKey = (season: number, month: number) => `${calendarYear(season, month)}-${String(month).padStart(2, "0")}`

export function monthText(season: number, month: number, style: "short" | "long" = "short"): string {
  return new Intl.DateTimeFormat("en-US", { month: style, year: "numeric", timeZone: "UTC" }).format(new Date(`${monthKey(season, month)}-01T00:00:00Z`))
}
export const monthName = (month: number) => monthText(2000, month).slice(0, 3)

/**
 * The record over every season in the range. Each season's rate arrives rounded to three places,
 * which still fixes its whole number of wins, so the total is weighted by games and exact.
 */
export function totalRecord(seasons: SeasonStatDatum[]): { wins: number; losses: number } | null {
  const known = seasons.filter(season => season.winPct !== null && season.gameCount > 0)
  if (!known.length) return null
  const games = known.reduce((sum, season) => sum + season.gameCount, 0)
  const wins = known.reduce((sum, season) => sum + Math.round(season.winPct! * season.gameCount), 0)
  return { wins, losses: games - wins }
}

/** Highest win rate, then more games, then the latest. Null until a month has enough games. */
export function bestMonth(cells: HeatmapCell[]): HeatmapCell | null {
  return cells.filter(cell => cell.wins + cell.losses >= BEST_MINIMUM).sort((a, b) =>
    rateOf(b) - rateOf(a) || b.wins + b.losses - a.wins - a.losses || monthKey(b.seasonYear, b.month).localeCompare(monthKey(a.seasonYear, a.month)))[0] ?? null
}

/** Games that count in the record but have no month in the grid, with their seasons. */
export function outsideGrid(cells: HeatmapCell[], seasons: SeasonStatDatum[]): { games: number; seasons: number[] } {
  const shown = new Map<number, number>()
  for (const cell of cells) shown.set(cell.seasonYear, (shown.get(cell.seasonYear) ?? 0) + cell.wins + cell.losses)
  const short = seasons.map(season => ({ year: season.seasonYear, games: season.gameCount - (shown.get(season.seasonYear) ?? 0) })).filter(season => season.games > 0)
  return { games: short.reduce((sum, season) => sum + season.games, 0), seasons: short.map(season => season.year) }
}

/** Five steps from fewer to more wins. */
export const shadeOf = (rate: number) => Math.min(4, Math.floor(rate * 5 + 1e-9))
