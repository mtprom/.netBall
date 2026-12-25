import { useRef, useState } from "react"
import { Link, useSearchParams } from "react-router-dom"
import { loadEdition } from "@/api/editions"
import { getMatchupHistory, getSeasonAverages, getUpcomingGames, getResults, getTeamAverages } from "@/api/games"
import StandingsNotice from "../components/standings/StandingsNotice"
import { getStandings } from "@/api/standings"
import HeadToHead from "@/components/games/HeadToHead"
import MatchPoster from "@/components/games/MatchPoster"
import PreviousMeetings from "@/components/games/PreviousMeetings"
import Slate from "@/components/games/Slate"
import { SectionHead } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import { Bones, Message, Notice } from "@/components/paper/States"
import PlayersToWatch from "@/components/players/PlayersToWatch"
import ResultDialog from "@/components/results/ResultDialog"
import { ResultsStatus, FinalsDialog } from "@/components/results/ScoreStrip"
import { TEAM_INFO } from "@/data/teams"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useRequest } from "@/hooks/useRequest"
import { gamePath } from "@/lib/links"
import { chicagoDate, formatDay, plural } from "@/lib/format"
import { daysOff, easternToday, featured, inTipOrder, longName, nickname, phaseOf, previewFacts, shortName, slateDay, tipoff, whenText } from "@/lib/slate"
import type { StandingsEntry, UpcomingGame } from "@/types"
import type { Result } from "@/types/daily"

export default function GamePreviewPage() {
  usePageTitle("Games")
  const [params, setParams] = useSearchParams()
  const feature = useRef<HTMLDivElement>(null)

  // No polling. Each request extends the endpoint's 30-minute sliding cache, so a page that kept
  // asking would keep an old slate alive for every reader.
  const upcoming = useRequest("upcoming", getUpcomingGames)
  const standings = useRequest("standings", getStandings)
  const games = inTipOrder(upcoming.data ?? [])

  const today = easternToday()
  const day = games.map(slateDay).find(Boolean) ?? today
  const asked = params.get("game")
  const found = games.find(({ game }) => game.id === asked)
  // Wait for standings before choosing, so the feature does not change under the reader.
  const selected = found ?? (standings.state === "loading" ? null : featured(games, standings.data ?? []))
  const times = games.flatMap(entry => phaseOf(entry) === "scheduled" ? [tipoff(entry)!] : [])
  const allPm = times.every(time => time.endsWith("PM"))

  function select(id: string) {
    const next = new URLSearchParams(params)
    next.set("game", id)
    setParams(next, { replace: true, preventScrollReset: true })
    // The preview sits above the slate on narrow screens.
    if (window.innerWidth <= 850) feature.current?.scrollIntoView({ block: "start" })
  }

  return (
    <>
      <SectionHead title="Games" level={1}>
        <small className="slate-note">
          <span>{formatDay(day, { weekday: "long", month: "short", day: "numeric" })}</span>
          {upcoming.data && <span>{plural(games.length, "game")}</span>}
          {times.length > 0 && <span>{allPm ? "PM Central" : "Central time"}</span>}
        </small>
      </SectionHead>

      {upcoming.state === "error" && upcoming.data && <Notice onRetry={upcoming.retry} busy={upcoming.refreshing}>The latest check failed. This slate may be out of date.</Notice>}
      {games.length > 0 && day < today && <Notice onRetry={upcoming.retry} busy={upcoming.refreshing}>This slate is from {formatDay(day, { weekday: "long", month: "long", day: "numeric" })}. Today’s hasn’t arrived.</Notice>}
      {games.length > 0 && <StandingsNotice request={standings} />}
      {asked && !found && games.length > 0 && <Notice>The game in this link isn’t on today’s slate. Showing the featured game instead.</Notice>}

      {upcoming.state === "loading" || (games.length > 0 && !selected) ? (
        <div className="matchday"><Bones rows={1} height={430} label="Loading today’s games" /><Bones rows={7} height={46} label="Loading the slate" /></div>
      ) : !upcoming.data ? (
        <Message title="Today’s games didn’t load" onRetry={upcoming.retry} busy={upcoming.refreshing}>You can still browse Standings and Teams.</Message>
      ) : !selected ? (
        <Message title="No games listed today" action={<>
          <button className="link" disabled={upcoming.refreshing} onClick={upcoming.retry}>{upcoming.refreshing ? "Checking…" : "Check again"}</button>
          <Link className="secondary" to="/standings">See the standings <Icon name="right" /></Link>
        </>}>It may be an off day, or the schedule may not have arrived yet.</Message>
      ) : (
        <Preview entry={selected} standings={standings.data ?? []} featureRef={feature}>
          <h2>{day === chicagoDate() && times.length > 0 && allPm ? "Tonight’s slate" : "The slate"}</h2>
          <Slate games={games} selectedId={selected.game.id} allPm={allPm} onSelect={select} />
        </Preview>
      )}
    </>
  )
}

type PreviewProps = {
  entry: UpcomingGame
  standings: StandingsEntry[]
  featureRef: React.RefObject<HTMLDivElement>
  children: React.ReactNode
}

function Preview({ entry, standings, featureRef, children }: PreviewProps) {
  const { game, homeTeam, visitorTeam } = entry
  const day = slateDay(entry)
  const ids = [visitorTeam.id, homeTeam.id]
  const averages = useRequest(`averages-${ids}`, () => getTeamAverages(ids))
  const matchup = useRequest(`matchup-${ids}`, () => getMatchupHistory(homeTeam.id, visitorTeam.id))
  const players = useRequest(`players-${ids}`, () => getSeasonAverages(ids))
  const paperDay = chicagoDate()
  const edition = useRequest(`edition-${paperDay}`, () => loadEdition(paperDay, false))
  const dayBefore = day && new Date(Date.parse(day) - 864e5).toISOString().slice(0, 10)
  const finals = useRequest(dayBefore && `results-${dayBefore}`, () => getResults(dayBefore!))
  const [open, setOpen] = useState<"all" | Result | null>(null)

  const phase = phaseOf(entry)
  const join = game.neutralSite ? "vs." : "at"
  const side = (team: typeof homeTeam) => ({
    team,
    row: standings.find(row => row.team.id === team.id),
    off: daysOff(averages.data?.find(row => row.teamId === team.id)?.lastPlayed, day),
  })
  const facts = previewFacts([side(visitorTeam), side(homeTeam)])
  const stories = edition.data?.stories.filter(story => story.teamId !== null && ids.includes(story.teamId)) ?? []
  // The current feed cannot say whether a site is neutral, so the home city is only added when it is known.
  const place = [game.arena, game.neutralSite === false && TEAM_INFO[homeTeam.id]?.city, game.neutralSite && "Neutral site"].filter(Boolean).join(" · ")

  return (
    <>
      <div className="matchday">
        <article className="matchup" ref={featureRef} aria-labelledby="matchup-title">
          <MatchPoster entry={entry} caption={place} />
          <p className="kicker">{shortName(visitorTeam)} {join} {shortName(homeTeam)} / {whenText(entry)}</p>
          <h2 id="matchup-title">{nickname(visitorTeam)} {join} <em>{nickname(homeTeam)}</em></h2>
          <div className="copy" aria-live="polite">
            <span className="sr-only">Showing {longName(visitorTeam)} {join} {longName(homeTeam)}. </span>
            {(phase === "final" || phase === "started") && <p><strong>{shortName(visitorTeam)} {game.visitorScore}, {shortName(homeTeam)} {game.homeScore}.</strong> {phase === "final" ? "This one is over. The records below may already include it." : "Scores here can trail the game by half an hour or more."}</p>}
            {phase === "unconfirmed" && <p>The schedule lists no tip time or score. The game may be about to start, postponed or waiting for a time.</p>}
            {phase === "postponed" && <p>This game is off. No new date is listed here.</p>}
            {facts.length > 0 && <p>{facts.join(" ")}</p>}
          </div>
          <p className="game-actions"><Link className="secondary" to={gamePath(game)}>{phase === "final" || phase === "started" ? "Score and recap" : "Game Center"} <Icon name="right" /></Link></p>
          {stories.length > 0 && (
            <ul className="in-paper">
              {stories.map(story => <li key={story.id}><Link to="/"><small>In today’s paper</small>{story.headline} <Icon name="right" /></Link></li>)}
            </ul>
          )}
        </article>
        <aside>{children}</aside>
      </div>

      <SectionHead title="Head to head">
        {finals.data && finals.data.games.length > 0 && <button type="button" className="link" onClick={() => setOpen("all")}>{day === easternToday() ? "Last night’s scores" : "The night before"} <Icon name="right" /></button>}
      </SectionHead>
      {dayBefore && <ResultsStatus request={finals} />}
      {averages.state === "error" && <Notice onRetry={averages.retry} busy={averages.refreshing}>Team averages didn’t load.</Notice>}
      {averages.state === "loading" ? <Bones rows={1} height={230} label="Loading the comparison" /> : <HeadToHead entry={entry} standings={standings} averages={averages.data ?? []} />}

      <div className="pairs meetings-row">
        <section>
          <SectionHead title="Previous meetings" />
          {matchup.state === "loading" ? <Bones rows={5} label="Loading previous meetings" />
            : !matchup.data ? <Message title="Previous meetings didn’t load" onRetry={matchup.retry} busy={matchup.refreshing}>The rest of the preview still works.</Message>
            : matchup.data.games.length === 0 ? <Message title="No meetings on record">The archive has no finished games between these teams.</Message>
            : <PreviousMeetings matchup={matchup.data} />}
        </section>
        <section>
          <SectionHead title="Players to watch" />
          {matchup.state === "loading" || players.state === "loading" ? <Bones rows={5} label="Loading players to watch" />
            : !players.data ? <Message title="Player averages didn’t load" onRetry={players.retry} busy={players.refreshing}>They are needed to pick out the players to watch.</Message>
            : !matchup.data ? <p className="copy muted">This list is drawn from the last meeting, which didn’t load.</p>
            : matchup.data.games.length === 0 ? <p className="copy muted">This list is drawn from the last meeting. There isn’t one yet.</p>
            : <PlayersToWatch key={game.id} matchup={matchup.data} seasonAverages={players.data} />}
        </section>
      </div>

      {open === "all" && finals.data && <FinalsDialog slate={finals.data} onOpen={setOpen} onClose={() => setOpen(null)} />}
      {open && open !== "all" && <ResultDialog key={open.id} game={open} onClose={() => setOpen(null)} />}
    </>
  )
}
