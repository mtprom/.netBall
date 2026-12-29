import { slateDay, tipInstant } from "@/lib/slate"
import type { MatchupGame, UpcomingGame } from "@/types"
import type { GameDetail } from "@/types/game"
import { getMatchupHistory, getUpcomingGames } from "./games"
import axios from "axios"
import { apiClient } from "./client"

type Address = { id: string; visitorTeamId: number | null; homeTeamId: number | null }

const UNKNOWN = { period: null, clock: null, homePeriods: [], visitorPeriods: [], homePlayers: [], visitorPlayers: [], pregame: null, updatedAt: null }

function fromSlate(entry: UpcomingGame): GameDetail {
  const { game } = entry
  const begun = game.status === "Final" || game.status === "In Progress"
  return {
    ...UNKNOWN,
    // Only the live feed sends tipoff. Without it a new check would bring back the same answer.
    awaited: game.tipoff !== undefined,
    id: game.id, gameDate: slateDay(entry) ?? game.date.slice(0, 10), status: game.status,
    tipoff: begun ? null : tipInstant(entry)?.toISOString() ?? null,
    arena: game.arena, neutralSite: game.neutralSite ?? null,
    homeTeamId: game.homeTeamId, visitorTeamId: game.visitorTeamId,
    homeScore: begun ? game.homeScore : null, visitorScore: begun ? game.visitorScore : null,
  }
}

function fromMeeting({ game, homePlayerStats, visitorPlayerStats }: MatchupGame): GameDetail {
  return {
    ...UNKNOWN,
    id: game.id, gameDate: game.date.slice(0, 10), status: "Final", tipoff: null,
    arena: game.arena, neutralSite: null,
    homeTeamId: game.homeTeamId, visitorTeamId: game.visitorTeamId, homeScore: game.homeScore, visitorScore: game.visitorScore,
    homePlayers: homePlayerStats, visitorPlayers: visitorPlayerStats,
  }
}

/** Only a missing final warrants checking the slate and recent meetings. */
export async function loadGame({ id, visitorTeamId, homeTeamId }: Address): Promise<GameDetail | null> {
  try {
    const { data } = await apiClient.get<GameDetail>(`/api/games/${id}`)
    return data
  } catch (error) {
    if (!axios.isAxiosError(error) || error.response?.status !== 404) throw error
  }

  const [slate, meetings] = await Promise.allSettled([
    getUpcomingGames(),
    visitorTeamId && homeTeamId ? getMatchupHistory(homeTeamId, visitorTeamId) : Promise.resolve(null),
  ])
  const meeting = meetings.status === "fulfilled" && meetings.value?.games.find(({ game }) => game.id === id)
  if (meeting) return fromMeeting(meeting)
  const entry = slate.status === "fulfilled" && slate.value.find(({ game }) => game.id === id)
  if (entry) return fromSlate(entry)
  const failure = [meetings, slate].find(result => result.status === "rejected")
  if (failure?.status === "rejected") throw failure.reason
  return null
}
