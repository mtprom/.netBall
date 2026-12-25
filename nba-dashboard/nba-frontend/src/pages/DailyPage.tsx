// The replay test loads this module without the app's Vite config, so imports stay relative.
import { Link, useSearchParams } from "react-router-dom"
import type { Edition } from "../api/daily"
import { loadEdition, toPaper } from "../api/editions"
import { getUpcomingGames } from "../api/games"
import { getResults } from "../api/pending"
import { getStandings } from "../api/standings"
import Correction from "../components/daily/Correction"
import EditionBar from "../components/daily/EditionBar"
import FrontPage from "../components/daily/FrontPage"
import TeamPanel from "../components/daily/TeamPanel"
import Tonight from "../components/daily/Tonight"
import { Bones, Message, Notice } from "../components/paper/States"
import ScoreStrip from "../components/results/ScoreStrip"
import { usePageTitle } from "../hooks/usePageTitle"
import { useRequest } from "../hooks/useRequest"
import { chicagoDate, formatDay } from "../lib/format"
import { parseTeam, readerPath } from "../lib/links"
import { TEAM_INFO } from "../data/teams"

const MINUTE = 60_000
const TEAM_KEY = "netball.team"

function storedTeam(): number | null {
  try { return parseTeam(localStorage.getItem(TEAM_KEY)) } catch { return null }
}

export default function DailyPage() {
  usePageTitle("Daily")
  const [params, setParams] = useSearchParams()
  const demo = params.has("demo")
  const today = chicagoDate()
  const asked = params.get("date")
  const date = asked && /^\d{4}-\d\d-\d\d$/.test(asked) && Number.isFinite(Date.parse(asked)) && asked <= today ? asked : today
  const dayBefore = new Date(Date.parse(date) - 864e5).toISOString().slice(0, 10)

  const version = params.get("revision")
  const revision = version && /^[1-9]\d{0,3}$/.test(version) ? Number(version) : null

  const edition = useRequest(demo ? "edition-demo" : `edition-${date}-${revision ?? "latest"}`, () => loadEdition(date, demo, revision), MINUTE)
  const paper = edition.data
  const settled = edition.state !== "loading"
  const gameDate = paper?.gameDate ?? dayBefore
  const slate = useRequest(settled && !demo ? `results-${gameDate}` : null, () => getResults(gameDate), 5 * MINUTE)
  const standings = useRequest(demo ? null : "standings", getStandings)
  const upcoming = useRequest(demo ? null : "upcoming", getUpcomingGames)

  const teamId = parseTeam(params.get("team")) ?? storedTeam() ?? paper?.stories[0]?.teamId ?? standings.data?.[0]?.team.id ?? 1610612759

  function change(name: string, value: string | null) {
    const next = new URLSearchParams(params)
    if (value === null) next.delete(name)
    else next.set(name, value)
    if (name === "date") next.delete("revision")
    setParams(next, { replace: name === "team", preventScrollReset: true })
  }
  function chooseTeam(id: number) {
    const team = TEAM_INFO[id].abbreviation
    try { localStorage.setItem(TEAM_KEY, team) } catch { /* the address still carries the choice */ }
    change("team", team)
  }

  if (demo) return <DailyView demo paper={paper} message={settled ? "Sample unavailable." : "Checking the morning edition…"} />

  const results = slate.data
  const lastNight = date === today && gameDate === dayBefore
  return (
    <>
      <EditionBar date={date} today={today} paper={paper} onChange={day => change("date", day === today ? null : day)} />
      <Link className="link mt-3" to={readerPath(date, undefined, revision ?? undefined)}>Reading Room</Link>
      {edition.state === "error" && paper && <Notice onRetry={edition.retry} busy={edition.refreshing}>The latest check failed. This is the edition loaded earlier.</Notice>}
      {!settled ? <div className="py-7"><Bones rows={1} height={430} label="Loading the edition" /></div>
        : paper ? <><Correction paper={paper} onRevision={number => change("revision", number === null ? null : String(number))} /><FrontPage key={`${paper.edition}-${paper.revision?.number ?? 1}`} paper={paper} demo={false} /></>
        : edition.state === "error" ? <div className="py-7"><Message level={1} title="The edition didn’t load" onRetry={edition.retry} busy={edition.refreshing}>Scores and team pages still work.</Message></div>
        : <NoEdition date={date} today={today} revision={revision} onLatest={() => change("revision", null)} />}
      {results && !(paper?.schedule === "unconfirmed" && results.games.length === 0) && <ScoreStrip slate={results} title={lastNight ? "Last night" : formatDay(gameDate, { month: "short", day: "numeric" })} />}
      {results?.coverage === "partial" && <Notice onRetry={slate.retry} busy={slate.refreshing}>{results.games.length} of {results.expected} finals are in. The rest are still being checked.</Notice>}
      {slate.state === "error" && <Notice onRetry={slate.retry} busy={slate.refreshing}>{results ? "The latest score check failed. These finals may be out of date." : "Final scores didn’t load."}</Notice>}
      {date === today && upcoming.data && <Tonight games={upcoming.data} standings={standings.data ?? []} />}
      <TeamPanel teamId={teamId} onTeam={chooseTeam} standings={standings.data ?? []} />
    </>
  )
}

function NoEdition({ date, today, revision, onLatest }: { date: string; today: string; revision: number | null; onLatest: () => void }) {
  if (revision !== null) {
    return (
      <div className="no-edition">
        <p className="kicker">Morning paper</p>
        <h1>That version isn’t available.</h1>
        <p className="copy" role="status">No revision {revision} was found for this date.</p>
        <button type="button" className="link mt-4" onClick={onLatest}>View the latest issue</button>
      </div>
    )
  }
  return (
    <div className="no-edition">
      <p className="kicker">Morning paper</p>
      <h1>{date === today ? "No edition yet." : "No edition for this date."}</h1>
      <p className="copy" role="status">{date === today ? "Today’s paper hasn’t been published. The numbers below are current." : `Nothing was published on ${formatDay(date, { month: "long", day: "numeric", year: "numeric" })}.`}</p>
    </div>
  )
}

/** Renders one validated edition file. Used by the demo and the replay test. */
export function DailyView({ demo, paper, message }: { demo: boolean; paper: Edition | ReturnType<typeof toPaper> | null; message: string }) {
  if (!paper) return <p role="status" className="copy py-9">{message}</p>
  return <FrontPage paper={"stories" in paper ? paper : toPaper(paper)} demo={demo} />
}
