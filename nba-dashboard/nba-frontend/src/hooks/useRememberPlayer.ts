import { useEffect } from "react"
import { rememberPlayer } from "../lib/recent-players"
import type { PlayerHistoryPlayer } from "../types/player-history"

/** Adds a loaded player to the recently viewed list. */
export function useRememberPlayer(player: PlayerHistoryPlayer | undefined) {
  useEffect(() => {
    if (player) rememberPlayer({ id: player.playerId, name: player.playerName, teamId: player.currentTeamId, position: player.position })
  }, [player])
}
