import { useState } from "react"
import { Segments } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import Portrait from "@/components/paper/Portrait"
import { usePlayerSearch, walkResults } from "@/components/paper/SearchDialog"
import SeasonRange from "@/components/paper/SeasonRange"
import { seasonLabel } from "@/lib/season"
import type { PlayerHistoryFilter, PlayerHistorySearchResult } from "@/types/player-history"

/** Player search field with a results list. The current player shows as the placeholder. */
export function PlayerPicker({ selectedName, onSelect }: { selectedName: string; onSelect: (player: PlayerHistorySearchResult) => void }) {
  const [query, setQuery] = useState("")
  const { status, players, retry } = usePlayerSearch(query)
  const open = query.trim().length >= 2

  return (
    <div
      className="player-filter"
      onKeyDown={event => { if (event.key === "Escape") setQuery(""); else walkResults(event) }}
    >
      <label className="sr-only" htmlFor="player-search">Find a player</label>
      <div className="field">
        <Icon name="search" />
        <input id="player-search" type="text" inputMode="search" enterKeyHint="search" autoComplete="off" spellCheck={false} value={query} placeholder={selectedName || "Search by name"} onChange={event => setQuery(event.target.value)} />
      </div>
      {open && (
        <div className="player-results">
          <div role="status">
            {status === "loading" && <p className="py-3"><small>Searching…</small></p>}
            {status === "ready" && players.length === 0 && <p className="py-3"><small>No matching players. Try a last name.</small></p>}
          </div>
          {status === "error" && <p className="py-2"><small>Player search is unavailable.</small> <button type="button" className="link" onClick={retry}>Try again</button></p>}
          {players.map(player => (
            <button key={player.playerId} type="button" data-result className="row-link" onClick={() => { setQuery(""); onSelect(player) }}>
              <Portrait name={player.playerName} teamId={player.currentTeamId} size={36} />
              <span>{player.playerName}<small>{[player.position, player.currentTeamAbbreviation || "No current team", seasonLabel(player.firstSeasonYear) + (player.firstSeasonYear === player.lastSeasonYear ? "" : ` to ${seasonLabel(player.lastSeasonYear)}`)].filter(Boolean).join(" · ")}</small></span>
            </button>
          ))}
        </div>
      )}
    </div>
  )
}

interface PlayerHistoryFilterBarProps {
  filter: PlayerHistoryFilter
  availableSeasonYears: number[]
  onFilterChange: (filter: PlayerHistoryFilter) => void
  onReset: () => void
}

export default function PlayerHistoryFilterBar({ filter, availableSeasonYears, onFilterChange, onReset }: PlayerHistoryFilterBarProps) {
  return (
    <div className="filters">
      <SeasonRange years={availableSeasonYears} from={filter.fromSeason} to={filter.toSeason} onChange={(fromSeason, toSeason) => onFilterChange({ ...filter, fromSeason, toSeason })} />
      <div className="filter">
        <span className="kicker quiet" aria-hidden="true">Trend</span>
        <Segments label="Trend view" value={filter.granularity} options={[{ value: "game", label: "By game" }, { value: "season", label: "By season" }]} onChange={granularity => onFilterChange({ ...filter, granularity })} />
      </div>
      <button type="button" className="link" onClick={onReset}><Icon name="retry" />Reset</button>
    </div>
  )
}
