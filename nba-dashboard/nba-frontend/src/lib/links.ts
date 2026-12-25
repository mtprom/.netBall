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

type Fixture = { id: string; visitorTeamId: number; homeTeamId: number }

/** A game's own page, such as `/games/bos-at-sas-0022600300`. The teams let it load from their recent meetings. */
export const gamePath = ({ id, visitorTeamId, homeTeamId }: Fixture) =>
  `/games/${[visitorTeamId, homeTeamId].map(team => (TEAM_INFO[team]?.abbreviation ?? String(team)).toLowerCase()).join("-at-")}-${id}`

export function parseGame(value: string | undefined): { id: string; visitorTeamId: number | null; homeTeamId: number | null } | null {
  const match = value?.match(/^(?:([a-z0-9]+)-at-([a-z0-9]+)-)?(\d{10})$/i)
  return match ? { id: match[3], visitorTeamId: parseTeam(match[1] ?? null), homeTeamId: parseTeam(match[2] ?? null) } : null
}

export function readerPath(date: string, story?: string, revision?: number) {
  const params = new URLSearchParams({ date })
  if (revision) params.set("revision", String(revision))
  if (story !== undefined) params.set("story", story)
  return `/reading-room?${params}`
}
