import type { HistoryGame } from "@/types/history"

export const HEATMAP_MONTHS = [10, 11, 12, 1, 2, 3, 4]
export const HEATMAP_MONTH_LABELS: Record<number, string> = {
  10: "Oct", 11: "Nov", 12: "Dec", 1: "Jan", 2: "Feb", 3: "Mar", 4: "Apr",
}

export function getMargin(game: HistoryGame): number {
  return Math.abs(game.homeScore - game.awayScore)
}
