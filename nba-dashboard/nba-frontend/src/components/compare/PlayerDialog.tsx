import { useState } from "react"
import Dialog from "@/components/paper/Dialog"
import Icon from "@/components/paper/Icon"
import PlayerRow from "@/components/paper/PlayerRow"
import RecentPlayers from "@/components/paper/RecentPlayers"
import { usePlayerSearch, walkResults } from "@/components/paper/SearchDialog"
import type { PlayerRef } from "@/lib/recent-players"

type Props = {
  /** The player on this side now, marked in the results. */
  current: number | null
  /** The player on the other side, who cannot be picked twice. */
  other: { id: number; name: string } | null
  onPick: (player: PlayerRef) => void
  onClose: () => void
}

export default function PlayerDialog({ current, other, onPick, onClose }: Props) {
  const [query, setQuery] = useState("")
  const { status, players, retry } = usePlayerSearch(query)
  const typed = query.trim().length >= 2
  const shown = players.filter(player => player.playerId !== other?.id).slice(0, 8)
  const taken = players.some(player => player.playerId === other?.id)

  return (
    <Dialog title="Choose a player" onClose={onClose}>
      <div onKeyDown={walkResults}>
        <div className="field">
          <Icon name="search" />
          <input data-autofocus type="text" inputMode="search" enterKeyHint="search" aria-label="Search players" placeholder="Search by name" autoComplete="off" spellCheck={false} value={query} onChange={event => setQuery(event.target.value)} />
        </div>
        {!typed && (
          <>
            <p className="mt-4"><small>Accents are optional. Players from any season since 1996–97 are here.</small></p>
            <RecentPlayers onPick={onPick} without={other?.id} />
          </>
        )}
        {typed && shown.length > 0 && (
          <div className="rows mt-3">
            {shown.map(player => {
              const entry = { id: player.playerId, name: player.playerName, teamId: player.currentTeamId, position: player.position }
              return <PlayerRow key={entry.id} player={entry} onPick={() => onPick(entry)}>{entry.id === current && <><Icon name="check" /><span className="sr-only">Showing now</span></>}</PlayerRow>
            })}
          </div>
        )}
        {status === "error" && <p className="flex items-center justify-between gap-3 py-3">Player search is unavailable right now.<button type="button" className="link" onClick={retry}>Try again</button></p>}
        <div role="status">
          {status === "loading" && <p className="mt-4"><small>Searching players…</small></p>}
          {typed && status === "ready" && (
            <>
              {shown.length > 0 && <span className="sr-only">{shown.length} results</span>}
              {taken && <p className="mt-4"><small>{other!.name} is already on the other side.</small></p>}
              {!shown.length && !taken && <div className="py-6"><h3>No matches found.</h3><p className="copy">Try a last name.</p></div>}
            </>
          )}
        </div>
      </div>
    </Dialog>
  )
}
