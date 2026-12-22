import { useState, type ReactNode } from "react"
import { Link } from "react-router-dom"
import { getHotPlayers, getHotTeams } from "@/api/hot"
import { SectionHead, Segments } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import { Bones, Message, Notice } from "@/components/paper/States"
import TeamMark from "@/components/paper/TeamMark"
import { useRequest } from "@/hooks/useRequest"
import { percent, signed } from "@/lib/format"
import { playerPath, teamPath } from "@/lib/links"
import { longName, shortName } from "@/lib/slate"
import type { HotPlayer, HotTeam } from "@/types"

export type FormView = { of: "players" | "teams"; trend: "hot" | "cold"; against: "earlier" | "last-season" }

const SHORT_LIST = 10

/** Every player or team the API ranks by its overall form score. */
export default function FormTable({ window, view, onView }: { window: number; view: FormView; onView: (change: Partial<FormView>) => void }) {
  const season = view.against === "last-season"
  const span = season ? "season" : String(window)
  const players = useRequest(view.of === "players" ? `form-players-${span}` : null, () => getHotPlayers(span))
  const teams = useRequest(view.of === "teams" ? `form-teams-${span}` : null, () => getHotTeams(span))
  const request = view.of === "players" ? players : teams
  const count = (view.of === "players" ? players : teams).data?.[view.trend].length ?? 0
  const [openFor, setOpenFor] = useState("")
  const key = `${view.of}-${view.trend}-${span}`
  const all = openFor === key
  const limit = all ? count : SHORT_LIST
  const compared = season ? "this season against last season" : `the last ${window} ${view.of === "players" ? "appearances" : "games"} against earlier ones this season`

  return (
    <section>
      <SectionHead title="Overall form">
        <Segments label="Compared with" value={view.against} onChange={against => onView({ against })} options={[{ value: "earlier", label: "Earlier games" }, { value: "last-season", label: "Last season" }]} />
      </SectionHead>
      <div className="form-tools">
        <p className="muted">{view.of === "players"
          ? <>The form score compares {compared}. It adds up changes in scoring, true shooting, assists, rebounds and net rating.</>
          : <>The form score compares {compared}. It adds up changes in win rate, {season ? "net rating, offense and defense" : "margin, points scored and points allowed"}.</>}
        </p>
        <Segments label="Show" value={view.of} onChange={of => onView({ of })} options={[{ value: "players", label: "Players" }, { value: "teams", label: "Teams" }]} />
        <Segments label="Direction" value={view.trend} onChange={trend => onView({ trend })} options={[{ value: "hot", label: "Hottest" }, { value: "cold", label: "Coldest" }]} />
      </div>
      {request.state === "error" && request.data && <Notice onRetry={request.retry} busy={request.refreshing}>The latest refresh failed. This table may be out of date.</Notice>}
      {request.state === "loading" ? <Bones rows={8} height={52} label="Loading overall form" />
        : !request.data ? <Message title="Overall form didn’t load" onRetry={request.retry} busy={request.refreshing} />
        : count === 0 ? <Message title={`No ${view.of} to compare`}>{season ? "This needs results from both seasons." : `This needs at least ${window * 2} games this season.`}</Message>
        : (
          <>
            <div className="scroll-x">
              {view.of === "players"
                ? <PlayerRows rows={players.data![view.trend].slice(0, limit)} />
                : <TeamRows rows={teams.data![view.trend].slice(0, limit)} season={season} />}
            </div>
            <p className="flex flex-wrap items-center justify-between gap-x-5">
              <small>Smaller numbers show the change. {view.of === "players" ? "Shooting is averaged game by game." : ""}</small>
              {count > SHORT_LIST && <button type="button" className="link" aria-expanded={all} onClick={() => setOpenFor(all ? "" : key)}>{all ? "Show fewer" : `Show all ${count}`} <Icon name={all ? "up" : "down"} /></button>}
            </p>
          </>
        )}
    </section>
  )
}

const TEMPERATURE: [number, string][] = [[2, "On fire"], [0.8, "Hot"], [-0.8, "Steady"], [-2, "Cold"]]
// The API's own cutoffs: a score of exactly −0.8 is cold and −2 is ice cold.
const temperature = (score: number) => TEMPERATURE.find(([floor]) => (floor > 0 ? score >= floor : score > floor))?.[1] ?? "Ice cold"

function Cell({ value, change, good = change }: { value: ReactNode; change?: string; good?: string }) {
  const tone = good?.startsWith("+") ? "win" : good?.startsWith("−") ? "loss" : undefined
  return <td>{value}{change !== undefined && <small className={tone}>{change}</small>}</td>
}
const Score = ({ score }: { score: number }) => <td className="strong">{signed(score, 2)}<small>{temperature(score)}</small></td>
const rate = (value: number) => value.toFixed(3).replace(/^0/, "")

function PlayerRows({ rows }: { rows: HotPlayer[] }) {
  return (
    <table className="ledger form-table">
      <thead><tr><th scope="col">Player</th><th scope="col">Form</th><th scope="col">PTS</th><th scope="col">REB</th><th scope="col">AST</th><th scope="col">FG%</th><th scope="col"><abbr title="True shooting" className="no-underline">TS%</abbr></th><th scope="col"><abbr title="Net rating" className="no-underline">Net</abbr></th></tr></thead>
      <tbody>
        {rows.map(row => {
          // The API sends zeros when no advanced box score exists for a player's games.
          const recent = row.tsPct > 0 || row.ptsAvg === 0, both = recent && (row.baselineTsPct > 0 || row.baselinePtsAvg === 0)
          return (
            <tr key={row.playerId}>
              <th scope="row"><Link to={playerPath(row.playerId, row.playerName)}><TeamMark id={row.team.id} /><span>{row.playerName}<small>{[shortName(row.team), row.position].filter(Boolean).join(" · ")}</small></span></Link></th>
              <Score score={row.heatScore} />
              <Cell value={row.ptsAvg.toFixed(1)} change={signed(row.ptsDelta)} />
              <Cell value={row.rebAvg.toFixed(1)} change={signed(row.rebDelta)} />
              <Cell value={row.astAvg.toFixed(1)} change={signed(row.astDelta)} />
              <Cell value={percent(row.fgPct)} change={signed(row.fgPctDelta * 100)} />
              <Cell value={recent ? percent(row.tsPct) : "–"} change={both ? signed(row.tsPctDelta * 100) : undefined} />
              <Cell value={recent ? signed(row.netRating) : "–"} change={both ? signed(row.netRatingDelta) : undefined} />
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}

/** For whole seasons the API sends points per 100 possessions. For recent games it sends points per game. */
function TeamRows({ rows, season }: { rows: HotTeam[]; season: boolean }) {
  return (
    <table className="ledger form-table">
      <thead><tr><th scope="col">Team</th><th scope="col">Form</th><th scope="col">Record</th><th scope="col">Win rate</th><th scope="col">{season ? "Off rtg" : "Scored"}</th><th scope="col">{season ? "Def rtg" : "Allowed"}</th><th scope="col">{season ? "Net rtg" : "Margin"}</th></tr></thead>
      <tbody>
        {rows.map(row => {
          const allowed = row.windowPtsAllowed - row.baselineDefRating
          return (
            <tr key={row.team.id}>
              <th scope="row"><Link to={teamPath(row.team.id)}><TeamMark id={row.team.id} />{longName(row.team)}</Link></th>
              <Score score={row.heatScore} />
              <td>{row.windowWins}–{row.windowLosses}</td>
              <Cell value={rate(row.windowWinPct)} change={signed(row.winPctDelta, 3).replace("0.", ".")} />
              <Cell value={row.windowPtsScored.toFixed(1)} change={signed(row.scoringDelta)} />
              <Cell value={row.windowPtsAllowed.toFixed(1)} change={signed(allowed)} good={signed(-allowed)} />
              <Cell value={signed(row.windowNetRating)} change={signed(row.netRatingDelta)} />
            </tr>
          )
        })}
      </tbody>
    </table>
  )
}
