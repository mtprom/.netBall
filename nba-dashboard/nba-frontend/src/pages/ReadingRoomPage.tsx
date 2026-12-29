import { Link, useSearchParams } from "react-router-dom"
import { ReadingRoom, type Issue } from "../ReadingRoom"
import { allStories } from "../api/daily"
import { loadEdition } from "../api/editions"
import { EvidenceTable } from "../components/daily/StoryDialogs"
import EditionBar from "../components/daily/EditionBar"
import { Bones, Message, Notice } from "../components/paper/States"
import { usePageTitle } from "../hooks/usePageTitle"
import { useRequest } from "../hooks/useRequest"
import { chicagoDate, editionDate, formatDay, prose } from "../lib/format"
import { identityIn } from "../lib/franchise"
import { comparePath, gamePath, playerPath } from "../lib/links"
import { FIRST_SEASON, seasonOf } from "../lib/season"
import { readTeamEdition, teamStory } from "../lib/team-edition"
import type { Paper } from "../types/daily"

/** The issue's stories, with the opened team story or the followed team's one last. */
function readerStories(paper: Paper, selected: string | null) {
  const team = readTeamEdition()
  const stories = allStories(paper)
  const own = team === null ? null : teamStory(paper, team)
  const extra = paper.teamStories?.filter(story => story.id === selected || story === own) ?? []
  return [...stories, ...extra]
}

export function publishedIssue(paper: Paper, selected: string | null = null): Issue {
  const articles = readerStories(paper, selected).map(story => {
    const { playerId, playerName, game, teamId } = story
    const day = game?.gameDate ?? paper.gameDate
    const season = seasonOf(new Date(day + "T12:00:00Z"))
    const team = teamId && season >= FIRST_SEASON ? identityIn(teamId, season) : null
    const place = team?.fullName ?? story.place
    return {
      id: story.id, headline: story.headline, place, related: story.related,
      game: { id: story.gameId, result: story.resultText },
      body: <>
        <p className="kicker">{[place, day].filter(Boolean).join(" / ")}</p>
        {[story.deck, ...story.body, story.resultText !== story.deck && story.resultText].map((line, i) =>
          line && <p key={i}>{prose(line)}</p>)}
        {story.lastTime && <p className="last-time"><b className="kicker">Last time this happened</b> {prose(story.lastTime)}</p>}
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
    finals: { date: paper.gameDate, lines: paper.stories.length ? [] : paper.finals },
  }
}

export default function ReadingRoomPage() {
  const [params, setParams] = useSearchParams()
  const today = chicagoDate()
  const date = editionDate(params.get("date"), today)
  const selected = params.get("story")
  const edition = useRequest(`edition-${date}`, () => loadEdition(date, false))
  const paper = edition.data
  const story = paper && readerStories(paper, selected).find(item => item.id === selected)
  usePageTitle(story?.headline ?? "Reading Room")

  function go(day: string, id: string | null) {
    setParams(id === null ? { date: day } : { date: day, story: id }, { replace: selected !== null && id !== null })
  }

  return <div className="library">
    <EditionBar date={date} today={today} paper={paper} onChange={day => go(day, null)} />
    {edition.state === "loading" ? <Bones rows={1} height={350} label="Loading stories" />
      : !paper && edition.state === "error" ? <Message title="Stories didn’t load" level={1} onRetry={edition.retry} busy={edition.refreshing} />
      : !paper ? <Message title="No edition for this date" level={1}>Choose another date to browse the Reading Room.</Message>
      : <>
        {paper.note && <p>{paper.note}</p>}
        {(edition.state === "error" || paper.status === "limited") &&
          <Notice onRetry={edition.retry} busy={edition.refreshing}>
            {edition.state === "error" && "The latest check failed. Showing the earlier edition. "}
            {paper.status === "limited" && <>Limited edition. {paper.reason ?? (paper.schedule === "unconfirmed" ? "The schedule could not be confirmed." : "")}</>}
          </Notice>}
        {paper.status !== "limited" && paper.reason && <p>{paper.reason}</p>}
        {allStories(paper).some(item => !item.body.length && !item.evidence) &&
          <p className="copy my-4">This edition includes headlines without article text or evidence. Only published details are shown.</p>}
        {selected !== null && !story && <p role="status">This story is unavailable in this edition.</p>}
        <ReadingRoom issue={publishedIssue(paper, selected)} selected={selected} select={id => go(date, id)} />
      </>}
    <Link className="link my-6" to={`/daily?date=${date}`}>Back to Daily</Link>
  </div>
}
