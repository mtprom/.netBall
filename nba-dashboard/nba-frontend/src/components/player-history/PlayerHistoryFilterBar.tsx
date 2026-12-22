import { useState } from "react"
import { Segments } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import Portrait from "@/components/paper/Portrait"
import { usePlayerSearch, walkResults } from "@/components/paper/SearchDialog"
import SeasonRange from "@/components/paper/SeasonRange"
import { seasonLabel } from "@/lib/season"
import type { PlayerHistoryFilter, PlayerHistorySearchResult } from "@/types/player-history"

interface PlayerHistoryFilterBarProps {
  filter: PlayerHistoryFilter
  selectedName: string
  availableSeasonYears: number[]
  onSelectPlayer: (player: PlayerHistorySearchResult) => void
  onFilterChange: (filter: PlayerHistoryFilter) => void
  onReset: () => void
}

export default function PlayerHistoryFilterBar({ filter, selectedName, availableSeasonYears, onSelectPlayer, onFilterChange, onReset }: PlayerHistoryFilterBarProps) {
  const [query, setQuery] = useState("")
  const { status, players, retry } = usePlayerSearch(query)
  const open = query.trim().length >= 2

  return (
    <div className="filters">
      <div
        className="filter lead-filter player-filter"
        onKeyDown={event => { if (event.key === "Escape") setQuery(""); else walkResults(event) }}
      >
        <label className="kicker quiet" htmlFor="player-search">Player</label>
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
              <button key={player.playerId} type="button" data-result className="row-link" onClick={() => { setQuery(""); onSelectPlayer(player) }}>
                <Portrait name={player.playerName} teamId={player.currentTeamId} size={36} />
                <span>{player.playerName}<small>{[player.position, player.currentTeamAbbreviation || "No current team", seasonLabel(player.firstSeasonYear) + (player.firstSeasonYear === player.lastSeasonYear ? "" : ` to ${seasonLabel(player.lastSeasonYear)}`)].filter(Boolean).join(" · ")}</small></span>
              </button>
            ))}
          </div>
        )}
      </div>
      {filter.playerId !== null && availableSeasonYears.length > 0 && (
        <>
          <SeasonRange years={availableSeasonYears} from={filter.fromSeason} to={filter.toSeason} onChange={(fromSeason, toSeason) => onFilterChange({ ...filter, fromSeason, toSeason })} />
          <div className="filter">
            <span className="kicker quiet" aria-hidden="true">Trend</span>
            <Segments label="Trend view" value={filter.granularity} options={[{ value: "game", label: "Game" }, { value: "season", label: "Season" }]} onChange={granularity => onFilterChange({ ...filter, granularity })} />
          </div>
          <button type="button" className="link" onClick={onReset}><Icon name="retry" />Reset</button>
        </>
      )}
    </div>
  )
}
