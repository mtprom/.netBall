import { getJson } from "./client"
import type {
  HistoryMetrics,
  SeasonBarDatum,
  HeatmapCell,
  HistoryGame,
  SeasonStatDatum,
  BestWorstGames,
  LeaguePlacement,
} from "@/types/history"

export interface HistoryResponse {
  metrics: HistoryMetrics
  seasonBarData: SeasonBarDatum[]
  heatmapData: HeatmapCell[]
  closestGames: HistoryGame[]
  blowoutGames: HistoryGame[]
  seasonStats: SeasonStatDatum[]
  bestWorstGames: BestWorstGames | null
  leaguePlacement: LeaguePlacement | null
}

export const getHistory = (teamId: number | null, fromSeason: number, toSeason: number) =>
  getJson<HistoryResponse>("/api/history", { ...(teamId !== null && { teamId }), fromSeason, toSeason })
