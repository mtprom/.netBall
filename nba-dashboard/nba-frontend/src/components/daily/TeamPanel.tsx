import { useState } from "react"
import { Link } from "react-router-dom"
import { getHistory } from "../../api/history"
import { getRecentGames } from "../../api/pending"
import { CHART } from "../../data/palette"
import { TEAM_INFO } from "../../data/teams"
import { useRequest } from "../../hooks/useRequest"
import { formatDay, percent } from "../../lib/format"
import { teamPath } from "../../lib/links"
import { seasonLabel, seasonOf } from "../../lib/season"
import type { StandingsEntry } from "../../types"
import type { Result } from "../../types/daily"
import { Picker, SectionHead, Segments } from "../paper/controls"
import Icon from "../paper/Icon"
import Plot from "../paper/Plot"
import { Bones, Message, Notice } from "../paper/States"
import TeamMark, { Club } from "../paper/TeamMark"
import ResultDialog from "../results/ResultDialog"
import { abbr, forTeam, overtime } from "../results/results"

const TEAMS = Object.entries(TEAM_INFO).map(([id, info]) => ({ value: Number(id), label: info.fullName })).sort((a, b) => a.label.localeCompare(b.label))

export default function TeamPanel({ teamId, onTeam, standings }: { teamId: number; onTeam: (id: number) => void; standings: StandingsEntry[] }) {
  const recent = useRequest(`recent-${teamId}`, () => getRecentGames(teamId))
  const [side, setSide] = useState<"scored" | "allowed">("scored")
  const [open, setOpen] = useState<Result | null>(null)
  const info = TEAM_INFO[teamId]
  const row = standings.find(entry => entry.team.id === teamId)
  // The feed is newest first. The chart reads left to right in time.
  const games = [...(recent.data ?? [])].reverse()
  const sides = games.map(game => ({ game, ...forTeam(game, teamId) }))

  return (
    <section id="team-history">
      <SectionHead title="Team history"><Picker label="Team" value={teamId} options={TEAMS} onChange={onTeam} /></SectionHead>
      <div className="split">
        <div>
          <div className="bar">
            <div className="flex items-center gap-3">
              <TeamMark id={teamId} size={50} />
              <div>
                <h3>{info.name}{row && <> &nbsp;{row.wins}–{row.losses}</>}</h3>
                <small>
                  {row ? `No. ${row.confRank} in the ${info.conference}` : `${info.conference}ern Conference`}
                  {games.length > 0 && ` · Last ${games.length === 1 ? "game" : `${games.length} games`}`}
                </small>
              </div>
            </div>
            {games.length > 0 && <Segments label="Points shown" value={side} onChange={setSide} options={[{ value: "scored", label: "Scored" }, { value: "allowed", label: "Allowed" }]} />}
          </div>
          {recent.state === "error" && games.length > 0 && <Notice onRetry={recent.retry} busy={recent.refreshing}>The latest refresh failed. These results may be out of date.</Notice>}
          {recent.state === "loading" ? <Bones rows={1} height={262} label="Loading recent games" />
            : recent.state === "unavailable" ? <SeasonTrend teamId={teamId} />
            : games.length > 0 ? (
              <Plot
                title={`${info.name}, points ${side} in the last ${games.length} games`}
                kind="line"
                shade
                labelHeading="Game"
                labels={sides.map(entry => abbr(entry.opponentId))}
                details={sides.map(entry => `${formatDay(entry.game.gameDate, { month: "short", day: "numeric" })} ${entry.home ? "vs" : "at"} ${abbr(entry.opponentId)}, ${entry.won ? "won" : "lost"} ${entry.scored}–${entry.allowed}`)}
                series={[{ name: side === "scored" ? "Scored" : "Allowed", color: CHART.rust, values: sides.map(entry => entry[side]) }]}
                onSelect={i => setOpen(sides[i].game)}
                selectLabel="Open result"
              />
            ) : recent.state === "error" ? <Message title="Recent games didn’t load" onRetry={recent.retry} busy={recent.refreshing}>The rest of the page still works.</Message>
            : <Message title="No games yet">The {info.name} have no finished games this season.</Message>}
        </div>
        <div>
          <div className="bar"><h3>Recent results</h3><Link className="link" to="/standings">Standings <Icon name="right" /></Link></div>
          {recent.state === "loading" ? <Bones rows={5} label="Loading results" />
            : games.length > 0 ? (
              <ul className="result-lines">
                {[...sides].reverse().slice(0, 5).map(({ game, opponentId, won, scored, allowed, home }) => (
                  <li key={game.id}>
                    <button type="button" onClick={() => setOpen(game)} aria-label={`${won ? "Won" : "Lost"} ${scored}–${allowed} ${home ? "against" : "at"} ${TEAM_INFO[opponentId]?.fullName}, ${formatDay(game.gameDate)}. Open result`}>
                      <Club id={opponentId} label={`${home ? "" : "at "}${TEAM_INFO[opponentId]?.name}`} />
                      <span className={won ? "win" : "loss"}>{won ? "W" : "L"}</span>
                      <b>{scored}–{allowed}{game.overtimes > 0 && <small> {overtime(game.overtimes)}</small>}</b>
                    </button>
                  </li>
                ))}
              </ul>
            ) : <p className="copy muted">{recent.state === "unavailable" ? "Game-by-game results aren’t available yet." : recent.state === "error" ? "Results didn’t load." : "Nothing to list yet."}</p>}
          <Link className="link mt-2" to={teamPath(teamId)}>Full {info.name} history <Icon name="right" /></Link>
        </div>
      </div>
      {open && <ResultDialog game={open} onClose={() => setOpen(null)} />}
    </section>
  )
}

/** Ten seasons of win rate, for when game-by-game results are not available. */
function SeasonTrend({ teamId }: { teamId: number }) {
  const to = seasonOf()
  const { data, state, retry, refreshing } = useRequest(`trend-${teamId}`, () => getHistory(teamId, to - 9, to))
  const seasons = data?.seasonStats.filter(season => season.winPct !== null && season.gameCount > 0) ?? []
  if (state === "loading") return <Bones rows={1} height={262} label="Loading seasons" />
  if (!seasons.length) return <Message title="Team history didn’t load" onRetry={retry} busy={refreshing} />
  return (
    <>
      <p className="muted">Win rate by season</p>
      <Plot title={`${TEAM_INFO[teamId].name}, win rate by season`} kind="line" shade labelHeading="Season" labels={seasons.map(s => seasonLabel(s.seasonYear))} details={seasons.map(s => `${seasonLabel(s.seasonYear)} · ${s.gameCount} games`)} series={[{ name: "Win rate", color: CHART.rust, values: seasons.map(s => s.winPct) }]} format={percent} axisFormat={v => percent(v, 0)} />
    </>
  )
}
