import { getJson } from "./client"
import type { PlayerHistoryResponse, PlayerHistorySearchResult } from "@/types/player-history"

export const searchPlayers = (query: string) => getJson<PlayerHistorySearchResult[]>("/api/players/search", { query })

export const getPlayerHistory = (playerId: number, fromSeason: number, toSeason: number) =>
  getJson<PlayerHistoryResponse>("/api/players/history", { playerId, fromSeason, toSeason })
