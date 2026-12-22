import { forgetPlayers, useRecentPlayers, type PlayerRef } from "../../lib/recent-players"
import PlayerRow from "./PlayerRow"

type Props = { to?: (player: PlayerRef) => string; onPick?: (player: PlayerRef) => void; without?: number | null }

/** Players opened on this device, latest first. Nothing shows until there is one. */
export default function RecentPlayers({ to, onPick, without }: Props) {
  const players = useRecentPlayers().filter(player => player.id !== without)
  if (!players.length) return null
  return (
    <section className="search-group" aria-label="Recently viewed players">
      <div className="bar !mb-0">
        <h3 className="kicker">Recently viewed</h3>
        <button type="button" className="link" onClick={() => { forgetPlayers(); document.querySelector<HTMLElement>("dialog[open] input, main")?.focus({ preventScroll: true }) }}>Clear list</button>
      </div>
      <div className={to ? "rows recent-grid" : "rows"}>
        {players.map(player => <PlayerRow key={player.id} player={player} to={to?.(player)} onPick={onPick && (() => onPick(player))} />)}
      </div>
    </section>
  )
}
