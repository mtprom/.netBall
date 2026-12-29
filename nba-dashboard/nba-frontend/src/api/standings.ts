import { getJson } from "./client"
import type { StandingsEntry } from "@/types"

export const getStandings = () => getJson<StandingsEntry[]>("/api/standings")
