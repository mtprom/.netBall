import { useEffect, useRef, useState, type KeyboardEvent } from "react"
import { Link } from "react-router-dom"
import { findPlayers, findTeams } from "../../api/search"
import { SECTIONS } from "../../data/sections"
import { playerPath, teamPath } from "../../lib/links"
import type { PlayerHistorySearchResult } from "../../types/player-history"
import Dialog from "./Dialog"
import Icon from "./Icon"
import Portrait from "./Portrait"
import TeamMark from "./TeamMark"

type PlayerState = { status: "idle" | "loading" | "ready" | "error"; players: PlayerHistorySearchResult[] }

const IDLE: PlayerState = { status: "idle", players: [] }

export function usePlayerSearch(query: string): PlayerState & { retry: () => void } {
  const [state, setState] = useState<PlayerState>(IDLE)
  const [attempt, setAttempt] = useState(0)

  useEffect(() => {
    if (query.trim().length < 2) {
      setState(IDLE)
      return
    }
    const signal = { cancelled: false }
    setState(previous => ({ status: "loading", players: previous.players }))
    const timer = window.setTimeout(() => {
      findPlayers(query, signal)
        .then(players => { if (!signal.cancelled) setState({ status: "ready", players }) })
        .catch(() => { if (!signal.cancelled) setState({ status: "error", players: [] }) })
    }, 200)
    return () => {
      signal.cancelled = true
      window.clearTimeout(timer)
    }
  }, [query, attempt])

  return { ...state, retry: () => setAttempt(count => count + 1) }
}

/** Arrow keys walk through results; Enter in the field opens the first one. */
export function walkResults(event: KeyboardEvent<HTMLElement>) {
  const results = [...event.currentTarget.querySelectorAll<HTMLElement>("[data-result]")]
  const at = results.indexOf(document.activeElement as HTMLElement)
  if (event.key === "Enter" && at < 0 && event.target instanceof HTMLInputElement) {
    event.preventDefault()
    results[0]?.click()
  } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
    event.preventDefault()
    const next = at + (event.key === "ArrowDown" ? 1 : -1)
    if (next < 0) event.currentTarget.querySelector("input")?.focus()
    else results[Math.min(next, results.length - 1)]?.focus()
  }
}

export default function SearchDialog({ onClose }: { onClose: () => void }) {
  const [query, setQuery] = useState("")
  const input = useRef<HTMLInputElement>(null)
  const { status, players, retry } = usePlayerSearch(query)
  const teams = findTeams(query)
  const typed = query.trim().length > 0
  const shown = players.slice(0, 8)
  const nothing = typed && !teams.length && !shown.length && (status === "ready" || status === "idle")

  return (
    <Dialog title="Search" onClose={onClose}>
      <div onKeyDown={walkResults}>
        <div className="field">
          <Icon name="search" />
          <input ref={input} data-autofocus type="text" inputMode="search" enterKeyHint="search" aria-label="Search players and teams" placeholder="Player, team or abbreviation" autoComplete="off" spellCheck={false} value={query} onChange={event => setQuery(event.target.value)} />
          {typed && <button type="button" className="link" onClick={() => { setQuery(""); input.current?.focus() }}>Clear</button>}
        </div>
        {!typed && <p className="mt-4"><small>Accents are optional. Try a last name, a city or an abbreviation such as SAS.</small></p>}

        {!typed && (
          <nav aria-label="Browse sections" className="mt-4 flex flex-wrap gap-x-5">
            {SECTIONS.map(({ path, label }) => (
              <Link key={path} data-result className="link py-2" to={path} onClick={onClose}>{label}</Link>
            ))}
          </nav>
        )}

        {teams.length > 0 && (
          <section className="search-group" aria-label="Teams">
            <p className="kicker">Teams</p>
            <div className="rows">
              {teams.map(team => (
                <Link key={team.id} data-result className="row-link" to={teamPath(team.id)} onClick={onClose}>
                  <TeamMark id={team.id} size={34} />
                  <span>{team.fullName}<small>{team.abbreviation} · {team.conference}ern Conference</small></span>
                  <Icon name="right" />
                </Link>
              ))}
            </div>
          </section>
        )}

        {(shown.length > 0 || status === "error") && (
          <section className="search-group" aria-label="Players">
            <p className="kicker">Players</p>
            {status === "error" ? (
              <p className="flex items-center justify-between gap-3 py-3">Player search is unavailable right now.<button type="button" className="link" onClick={retry}>Try again</button></p>
            ) : (
              <div className="rows">
                {shown.map(player => (
                  <Link key={player.playerId} data-result className="row-link" to={playerPath(player.playerId, player.playerName)} onClick={onClose}>
                    <Portrait name={player.playerName} teamId={player.currentTeamId} />
                    <span>{player.playerName}<small>{[player.currentTeamName, player.position].filter(Boolean).join(" · ") || "No current team"}</small></span>
                    <Icon name="right" />
                  </Link>
                ))}
              </div>
            )}
          </section>
        )}

        <div role="status">
          {status === "loading" && <p className="mt-4"><small>Searching players…</small></p>}
          {typed && status === "ready" && <span className="sr-only">{shown.length + teams.length} results</span>}
          {nothing && (
            <div className="py-6">
              <h3>No matches found.</h3>
              <p className="copy">Try a last name or team abbreviation.</p>
            </div>
          )}
        </div>
      </div>
    </Dialog>
  )
}
