import { apiClient } from "./client"
import { getScoring, PROPOSED } from "./pending"
import type { HotPlayersResponse, HotTeamsResponse, ScoringBoard } from "@/types"

export async function getHotPlayers(window: string): Promise<HotPlayersResponse> {
  const { data } = await apiClient.get<HotPlayersResponse>("/api/hot/players", {
    params: { window },
  })
  return data
}

export async function getHotTeams(window: string): Promise<HotTeamsResponse> {
  const { data } = await apiClient.get<HotTeamsResponse>("/api/hot/teams", {
    params: { window },
  })
  return data
}

/**
 * Scoring gains across every eligible player. The current API only returns the players at either
 * end of its overall form score, so until the new endpoint exists the board is marked partial.
 */
export async function loadScoring(window: number): Promise<ScoringBoard> {
  if (PROPOSED) return getScoring(window)
  const { hot, cold } = await getHotPlayers(String(window))
  return { window, through: null, eligible: null, players: [...hot, ...cold] }
}
