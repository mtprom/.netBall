// Endpoints the redesign needs that the API does not serve yet. The fixture server in
// `dev/fixtures/api.ts` answers them. Without the build flag each call reports itself
// unavailable and sends no request, so pages can say so plainly.
// To adopt a finished endpoint, move its function to the matching API module without the guard.
import axios from "axios"
import { apiClient } from "./client"
import type { ScoringBoard, TeamAverages } from "../types"
import type { GameDetail } from "../types/game"
import type { EditionListing, Paper, Result, SlateResults } from "../types/daily"

export class Unavailable extends Error {}
export const PROPOSED = import.meta.env.VITE_PROPOSED_API === "1"

async function request<T>(path: string, params?: Record<string, string | number>): Promise<T> {
  if (!PROPOSED) throw new Unavailable(path)
  const { data } = await apiClient.get<T>(path, { params })
  return data
}

export const getResults = (date: string) => request<SlateResults>("/api/games/results", { date })

export const getRecentGames = async (teamId: number) =>
  (await request<{ games: Result[] }>(`/api/teams/${teamId}/recent`, { limit: 9 })).games

export const getTeamAverages = (teamIds: number[]) =>
  request<TeamAverages[]>("/api/teams/season-averages", { teamIds: teamIds.join(",") })

export const getScoring = (window: number) => request<ScoringBoard>("/api/hot/scoring", { window })

export const getEditions = async () => (await request<{ editions: EditionListing[] }>("/api/daily")).editions

/** Null means the server has no such record. A failed request throws. */
async function find<T>(path: string, params?: Record<string, string | number>): Promise<T | null> {
  try {
    return await request<T>(path, params)
  } catch (error) {
    if (axios.isAxiosError(error) && error.response?.status === 404) return null
    throw error
  }
}

/** The latest version of an issue unless a revision is named. */
export const getEdition = (date: string, revision?: number | null) =>
  find<Paper>(`/api/daily/${date}`, revision ? { revision } : undefined)
export const getGame = (id: string) => find<GameDetail>(`/api/games/${id}`)
