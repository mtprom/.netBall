import { useState } from "react"
import { Link, useSearchParams } from "react-router-dom"
import { loadEdition } from "../api/editions"
import { getResults, getUpcomingGames } from "../api/games"
import StandingsNotice from "../components/standings/StandingsNotice"
import { getStandings } from "../api/standings"
import EditionBar from "../components/daily/EditionBar"
import FrontPage from "../components/daily/FrontPage"
import { EditionPicker, NoTeamStory } from "../components/daily/TeamEdition"
import TeamPanel from "../components/daily/TeamPanel"
import Tonight from "../components/daily/Tonight"
import { Bones, Message, Notice } from "../components/paper/States"
import ScoreStrip, { ResultsStatus } from "../components/results/ScoreStrip"
import { usePageTitle } from "../hooks/usePageTitle"
import { useRequest } from "../hooks/useRequest"
import { chicagoDate, editionDate, formatDay } from "../lib/format"
import { parseTeam, readerPath } from "../lib/links"
import { readTeamEdition, teamPaper, teamStory, writeTeamEdition } from "../lib/team-edition"
import { abbr, TEAM_INFO } from "../data/teams"

const MINUTE = 60_000
const TEAM_KEY = "netball.team"

function storedTeam(): number | null {
  try { return parseTeam(localStorage.getItem(TEAM_KEY)) } catch { return null }
}

export default function DailyPage() {
  usePageTitle("Daily")
  const [params, setParams] = useSearchParams()
  const demo = params.has("demo")
  const [follow, setFollow] = useState(readTeamEdition)
  const today = chicagoDate()
  const date = editionDate(params.get("date"), today)
  const dayBefore = new Date(Date.parse(date) - 864e5).toISOString().slice(0, 10)

  const edition = useRequest(demo ? "edition-demo" : `edition-${date}`, () => loadEdition(date, demo), MINUTE)
  const paper = edition.data
  const settled = edition.state !== "loading"
  const gameDate = paper?.gameDate ?? dayBefore
  const slate = useRequest(settled && !demo ? `results-${gameDate}` : null, () => getResults(gameDate), 5 * MINUTE)
  const standings = useRequest(demo ? null : "standings", getStandings)
  const upcoming = useRequest(demo ? null : "upcoming", getUpcomingGames)

  const teamId = parseTeam(params.get("team")) ?? storedTeam() ?? follow ?? paper?.stories[0]?.teamId ?? standings.data?.[0]?.team.id ?? 1610612759

  function change(name: string, value: string | null) {
    const next = new URLSearchParams(params)
    if (value === null) next.delete(name)
    else next.set(name, value)
    setParams(next, { replace: name === "team", preventScrollReset: true })
  }
  function chooseTeam(id: number) {
    const team = abbr(id)
    try { localStorage.setItem(TEAM_KEY, team) } catch { /* the address still carries the choice */ }
    change("team", team)
  }
  function followTeam(id: number | null) {
    writeTeamEdition(id)
    setFollow(id)
    // The team panel follows the new choice. It can still show another team afterwards.
    if (id !== null) chooseTeam(id)
  }

  if (demo) return paper ? <FrontPage paper={paper} demo />
    : <p role="status" className="copy py-9">{settled ? "Sample unavailable." : "Checking the morning edition…"}</p>

  const results = slate.data
  const own = paper && follow !== null ? teamStory(paper, follow) : null
  const lastNight = date === today && gameDate === dayBefore
  return (
    <>
      <EditionBar date={date} today={today} paper={paper} onChange={day => change("date", day === today ? null : day)} />
      <div className="edition-tools">
        <Link className="link" to={readerPath(date)}>Reading Room</Link>
        <EditionPicker team={follow} onTeam={followTeam} />
      </div>
      {edition.state === "error" && paper && <Notice onRetry={edition.retry} busy={edition.refreshing}>The latest check failed. This is the edition loaded earlier.</Notice>}
      {!settled ? <div className="py-7"><Bones rows={1} height={430} label="Loading the edition" /></div>
        : paper ? <>
          {follow !== null && !own && <NoTeamStory key={follow} team={follow} paper={paper} finals={results?.games ?? []} upcoming={date === today ? upcoming.data ?? [] : []} />}
          <FrontPage key={`${paper.edition}-${own?.id}`} paper={own ? teamPaper(paper, own) : paper} demo={false} edition={own && follow !== null ? `${TEAM_INFO[follow]?.name} edition` : undefined} />
        </>
        : edition.state === "error" ? <div className="py-7"><Message level={1} title="The edition didn’t load" onRetry={edition.retry} busy={edition.refreshing}>Scores and team pages still work.</Message></div>
        : <NoEdition date={date} today={today} />}
      {results && !(paper?.schedule === "unconfirmed" && results.games.length === 0) && <ScoreStrip slate={results} title={lastNight ? "Last night" : formatDay(gameDate, { month: "short", day: "numeric" })} />}
      {settled && <ResultsStatus request={slate} />}
      <StandingsNotice request={standings} />
      {date === today && upcoming.state === "error" && <Notice onRetry={upcoming.retry} busy={upcoming.refreshing}>Today’s schedule didn’t load.</Notice>}
      {date === today && upcoming.data && <Tonight games={upcoming.data} standings={standings.data ?? []} />}
      <TeamPanel teamId={teamId} onTeam={chooseTeam} standings={standings.data ?? []} />
    </>
  )
}

function NoEdition({ date, today }: { date: string; today: string }) {
  return (
    <div className="no-edition">
      <p className="kicker">Morning paper</p>
      <h1>{date === today ? "No edition yet." : "No edition for this date."}</h1>
      <p className="copy" role="status">{date === today ? "Today’s paper hasn’t been published. Check below for available results." : `Nothing was published on ${formatDay(date, { month: "long", day: "numeric", year: "numeric" })}.`}</p>
    </div>
  )
}
