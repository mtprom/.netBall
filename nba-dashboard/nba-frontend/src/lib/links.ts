import { TEAM_INFO } from "../data/teams"
import { slug } from "./format"

// Readable, shareable addresses. The trailing number is the stable identity; the name is for people.
export const playerKey = (id: number, name: string) => `${slug(name)}-${id}`
export const playerPath = (id: number, name: string) => `/player-history?player=${playerKey(id, name)}`
/** Opens the comparison with one player in place and the other side still to choose. */
export const comparePath = (player: { id: number; name: string }) => `/compare?a=${playerKey(player.id, player.name)}`

export function parsePlayer(value: string | null): number | null {
  const match = value?.match(/(\d+)$/)
  return match ? Number(match[1]) : null
}

export const teamPath = (id: number) => `/history?team=${TEAM_INFO[id]?.abbreviation ?? id}`

export function parseTeam(value: string | null): number | null {
  if (!value) return null
  const found = Object.entries(TEAM_INFO).find(([id, info]) => id === value || info.abbreviation === value.toUpperCase())
  return found ? Number(found[0]) : null
}
