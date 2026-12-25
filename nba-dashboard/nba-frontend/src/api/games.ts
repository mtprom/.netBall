import type { Result, SlateResults } from "@/types/daily"
import { getJson } from "./client"
import type { UpcomingGame, MatchupHistory, PlayerSeasonAvg, TeamAverages } from "@/types"

export const getUpcomingGames = () => getJson<UpcomingGame[]>("/api/games/upcoming")

export const getMatchupHistory = (teamId: number, opponentId: number) =>
  getJson<MatchupHistory>(`/api/teams/${teamId}/matchup/${opponentId}`)

export const getSeasonAverages = (teamIds: number[]) =>
  getJson<Partial<Record<number, PlayerSeasonAvg>>>("/api/players/season-averages", { teamIds: teamIds.join(",") })

export const getResults = (date: string) => getJson<SlateResults>("/api/games/results", { date })

export const getRecentGames = async (teamId: number) =>
  (await getJson<{ games: Result[] }>(`/api/teams/${teamId}/recent`, { limit: 9 })).games

export const getTeamAverages = (teamIds: number[]) =>
  getJson<TeamAverages[]>("/api/teams/season-averages", { teamIds: teamIds.join(",") })
