import { storedList } from "./stored-list"

export type PlayerRef = { id: number; name: string; teamId: number | null; position: string }

const LIMIT = 6

const list = storedList("netball.recent-players.v1", (value): value is PlayerRef => {
  const player = value as PlayerRef | null
  return !!player && Number.isInteger(player.id) && typeof player.name === "string" && typeof player.position === "string"
    && (player.teamId === null || Number.isInteger(player.teamId))
})

/** Newest first, one entry per player. */
export function withRecent(players: PlayerRef[], player: PlayerRef): PlayerRef[] {
  return [player, ...players.filter(entry => entry.id !== player.id)].slice(0, LIMIT)
}

export const rememberPlayer = (player: PlayerRef) => { list.write(withRecent(list.read(), player)) }
export const forgetPlayers = () => { list.write([]) }
export const useRecentPlayers = list.useList
