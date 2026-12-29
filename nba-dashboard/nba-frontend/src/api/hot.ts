import { getJson } from "./client"
import type { HotPlayersResponse, HotTeamsResponse, ScoringBoard } from "@/types"

export const getHotPlayers = (window: string) => getJson<HotPlayersResponse>("/api/hot/players", { window })
export const getHotTeams = (window: string) => getJson<HotTeamsResponse>("/api/hot/teams", { window })
export const loadScoring = (window: number) => getJson<ScoringBoard>("/api/hot/scoring", { window })
