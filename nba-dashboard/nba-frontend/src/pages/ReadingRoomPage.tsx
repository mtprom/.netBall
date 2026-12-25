import { Link, useSearchParams } from "react-router-dom"
import { ReadingRoom, type Issue } from "../ReadingRoom"
import { loadEdition } from "../api/editions"
import Correction from "../components/daily/Correction"
import { EvidenceTable } from "../components/daily/StoryDialogs"
import { useEditionDates } from "../components/daily/useEditions"
import { Bones, Message, Notice } from "../components/paper/States"
import { usePageTitle } from "../hooks/usePageTitle"
import { useRequest } from "../hooks/useRequest"
import { chicagoDate, formatDay, prose } from "../lib/format"
import { identityIn } from "../lib/franchise"
import { comparePath, gamePath, playerPath } from "../lib/links"
import { FIRST_SEASON, seasonOf } from "../lib/season"
import type { Paper } from "../types/daily"
import { EditionNavigation } from "./EditionNavigation"

export function publishedIssue(paper: Paper): Issue {
  const articles = paper.stories.map(story => {
    const { playerId, playerName, game, teamId } = story
    const day = game?.gameDate ?? paper.gameDate
    const season = seasonOf(new Date(day + "T12:00:00Z"))
    const team = teamId && season >= FIRST_SEASON ? identityIn(teamId, season) : null
    const place = team?.fullName ?? story.place
    return {
      id: story.id, headline: story.headline, place, related: story.related,
      decision: "qualified" as const,
      game: story.gameId ? { id: story.gameId, result: story.resultText || "this game" } : undefined,
      body: <>
        <p className="kicker">{[place, day].filter(Boolean).join(" / ")}</p>
        {[story.deck, ...story.body, story.resultText !== story.deck && story.resultText].map((line, i) =>
          line && <p key={i}>{prose(line)}</p>)}
        {story.evidence && <details className="plot-data">
          <summary>See the evidence</summary>
          <EvidenceTable story={story} />
        </details>}
        {!story.evidence && story.sources.length > 0 && <p>Sources · {story.sources.join(" ")}</p>}
        <div className="flex flex-wrap gap-2">
          {playerId !== null && playerName && <>
            <Link className="secondary" to={comparePath({ id: playerId, name: playerName })}>Compare players</Link>
            <Link className="secondary" to={playerPath(playerId, playerName)}>Player profile</Link>
          </>}
          {game && <Link className="secondary" to={gamePath(game)}>The game</Link>}
        </div>
      </>,
    }
  })
  return {
    date: paper.edition, articles,
    empty: paper.schedule === "confirmedEmpty"
      ? `No NBA games were scheduled for ${formatDay(paper.gameDate, { month: "long", day: "numeric", year: "numeric" })}.` : undefined,
    finals: { date: paper.gameDate, lines: paper.finals },
  }
}

export default function ReadingRoomPage() {
  const [params, setParams] = useSearchParams()
  const dates = useEditionDates()
  const today = chicagoDate()
  const date = params.get("date") ?? today
  const selected = params.get("story")
  const version = params.get("revision")
  const revision = version && /^[1-9]\d{0,3}$/.test(version) ? Number(version) : null
  const valid = params.getAll("date").length <= 1 && /^\d{4}-\d\d-\d\d$/.test(date) && date >= "0001-01-01" && date <= today
    && Number.isFinite(Date.parse(date)) && new Date(date).toISOString().startsWith(date)
  const edition = useRequest(valid ? date + "-" + revision : null, () => loadEdition(date, false, revision))
  const paper = edition.data
  const story = paper?.stories.find(item => item.id === selected)
  usePageTitle(story?.headline ?? "Reading Room")

  function change(key: string, value: string | null) {
    const next = new URLSearchParams(params)
    next.set("date", date)
    if (value === null) next.delete(key)
    else next.set(key, value)
    setParams(next, { replace: key === "story" && selected !== null })
  }

  // Static files have no calendar. Offer adjacent days like the Daily edition bar.
  const days = dates.length || !valid ? dates : [-1, 1]
    .map(offset => new Date(Date.parse(date) + offset * 864e5).toISOString().slice(0, 10))
    .filter(day => day >= "0001-01-01" && day <= today)

  return <div className="library">
    <EditionNavigation key={date} date={valid ? date : ""} editions={days} />
    {!valid ? <Message title="Choose a valid edition date" level={1} />
      : edition.state === "loading" ? <Bones rows={1} height={350} label="Loading stories" />
      : !paper && edition.state === "error" ? <Message title="Stories didn’t load" level={1} onRetry={edition.retry} busy={edition.refreshing} />
      : !paper ? <Message title="No edition for this date" level={1}>Choose another date to browse the Reading Room.</Message>
      : <>
        <Correction paper={paper} onRevision={n => change("revision", n?.toString() ?? null)} />
        {paper.reconstructed && <span className="tag">Reconstructed</span>}
        {paper.note && <p>{paper.note}</p>}
        {(edition.state === "error" || paper.status === "limited") &&
          <Notice onRetry={edition.retry} busy={edition.refreshing}>
            {edition.state === "error" && "The latest check failed. Showing the earlier edition. "}
            {paper.status === "limited" && <>Limited edition. {paper.reason ?? (paper.schedule === "unconfirmed" ? "The schedule could not be confirmed." : "")}</>}
          </Notice>}
        {paper.status !== "limited" && paper.reason && <p>{paper.reason}</p>}
        {paper.stories.some(item => !item.body.length && !item.evidence) &&
          <p className="copy my-4">This edition includes headlines without article text or evidence. Only published details are shown.</p>}
        {selected !== null && !story && <p role="status">This story is unavailable in this edition.</p>}
        <ReadingRoom issue={publishedIssue(paper)} selected={selected} select={id => change("story", id)} />
      </>}
    <Link className="link my-6" to={valid ? `/daily?date=${date}${revision ? "&revision=" + revision : ""}` : "/daily"}>Back to Daily</Link>
  </div>
}
