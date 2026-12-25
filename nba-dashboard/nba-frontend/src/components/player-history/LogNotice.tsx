import type { Loaded } from "@/hooks/useRequest"
import type { PlayerHistoryResponse } from "@/types/player-history"
import { Notice } from "../paper/States"

export default function LogNotice({ request }: { request: Loaded<PlayerHistoryResponse> }) {
  const { data, state, retry, refreshing } = request
  if (!data) return null
  const { gameLog, metrics, player } = data
  const partial = gameLog.length < metrics.totalGames
  if (!partial && state !== "error") return null
  return (
    <Notice onRetry={retry} busy={refreshing}>
      {state === "error" && <>The latest refresh failed. The record for {player.playerName} may be out of date. </>}
      {partial && <>The game log for {player.playerName} includes {gameLog.length} of {metrics.totalGames} games. Recent averages use only the available appearances.</>}
    </Notice>
  )
}
