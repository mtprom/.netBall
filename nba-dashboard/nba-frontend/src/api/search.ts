import { TEAM_INFO } from "../data/teams"
import { fold } from "../lib/format"
import type { PlayerHistorySearchResult } from "../types/player-history"
import { searchPlayers } from "./player-history"

const TEAMS = Object.entries(TEAM_INFO)
  .map(([id, info]) => ({ id: Number(id), ...info, key: fold(`${info.city} ${info.fullName} ${info.abbreviation}`) }))
  .sort((a, b) => a.fullName.localeCompare(b.fullName))

export function findTeams(query: string) {
  const words = fold(query).split(" ").filter(Boolean)
  if (!words.length) return []
  const exact = TEAMS.filter(team => team.abbreviation.toLowerCase() === words.join(""))
  return exact.length ? exact : TEAMS.filter(team => words.every(word => team.key.split(" ").some(part => part.startsWith(word))))
}

function matches(player: PlayerHistorySearchResult, words: string[]) {
  const name = fold(player.playerName)
  return words.every(word => name.includes(word))
}

/**
 * The API compares names accent for accent, so "doncic" finds nothing. When the typed text has no hit,
 * retry with shorter beginnings ("don") and match the folded names here.
 */
export async function findPlayers(query: string, signal: { cancelled: boolean }): Promise<PlayerHistorySearchResult[]> {
  const text = query.trim()
  const words = fold(text).split(" ").filter(Boolean)
  if (!words.length) return []
  const direct = await searchPlayers(text)
  if (direct.length || text.length < 3) return direct
  for (let drop = 1; drop <= 6 && text.length - drop >= 2 && !signal.cancelled; drop++) {
    const found = (await searchPlayers(text.slice(0, -drop).trim())).filter(player => matches(player, words))
    if (found.length) return found
  }
  return []
}
