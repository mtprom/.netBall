import type { Result, SlateResults } from "@/types/daily"
import { apiClient } from "./client"
import type { UpcomingGame, MatchupHistory, PlayerSeasonAvg, TeamAverages } from "@/types"

export async function getUpcomingGames(): Promise<UpcomingGame[]> {
  const { data } = await apiClient.get<UpcomingGame[]>("/api/games/upcoming")
  return data
}

export async function getMatchupHistory(
  teamId: number,
  opponentId: number
): Promise<MatchupHistory> {
  const { data } = await apiClient.get<MatchupHistory>(
    `/api/teams/${teamId}/matchup/${opponentId}`
  )
  return data
}

export async function getSeasonAverages(
  teamIds: number[]
): Promise<Record<number, PlayerSeasonAvg>> {
  const { data } = await apiClient.get<Record<number, PlayerSeasonAvg>>(
    "/api/players/season-averages",
    { params: { teamIds: teamIds.join(",") } }
  )
  return data
}

export async function getResults(date: string) {
  const { data } = await apiClient.get<SlateResults>("/api/games/results", { params: { date } })
  return data
}

export async function getRecentGames(teamId: number) {
  const { data } = await apiClient.get<{ teamId: number; seasonYear: number; games: Result[] }>(
    `/api/teams/${teamId}/recent`, { params: { limit: 9 } }
  )
  return data.games
}

export async function getTeamAverages(teamIds: number[]) {
  const { data } = await apiClient.get<TeamAverages[]>("/api/teams/season-averages", {
    params: { teamIds: teamIds.join(",") },
  })
  return data
}
