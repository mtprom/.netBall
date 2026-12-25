import { useEffect, useRef, useState } from "react"
import { Link, useSearchParams } from "react-router-dom"
import { loadEdition } from "../api/editions"
import EditionBar from "../components/daily/EditionBar"
import { EvidenceDialog, ScoringSplit } from "../components/daily/StoryDialogs"
import { PageHead, Segments } from "../components/paper/controls"
import Icon from "../components/paper/Icon"
import Poster from "../components/paper/Poster"
import SavedDialog from "../components/paper/SavedDialog"
import { Bones, Message } from "../components/paper/States"
import { useToast } from "../components/paper/Toast"
import { usePageTitle } from "../hooks/usePageTitle"
import { useRequest } from "../hooks/useRequest"
import { chicagoDate, formatDay, prose } from "../lib/format"
import { identityIn } from "../lib/franchise"
import { comparePath, gamePath, playerPath, readerPath } from "../lib/links"
import { sameStory, useSavedStories, writeSaved } from "../lib/saved-stories"
import { FIRST_SEASON, seasonOf } from "../lib/season"
import type { Paper, Story } from "../types/daily"

export default function ReadingRoomPage() {
  const [params, setParams] = useSearchParams()
  const today = chicagoDate()
  const date = params.get("date") ?? today
  const id = params.get("story")
  const valid = /^\d{4}-\d\d-\d\d$/.test(date) && date >= "0001-01-01" && date <= today
    && Number.isFinite(Date.parse(date)) && new Date(date).toISOString().startsWith(date)
  const edition = useRequest(valid ? date : null, () => loadEdition(date, false))
  const paper = edition.data
  const story = id === null ? paper?.stories[0] : paper?.stories.find(item => item.id === id)
  const saved = useSavedStories()
  const [open, setOpen] = useState(false)
  usePageTitle(story?.headline ?? "Reading Room")

  return <>
    <EditionBar date={valid ? date : today} today={today} paper={paper} onChange={date => setParams({ date })} />
    <PageHead kicker="Reading Room" title={<>The <em>clippings.</em></>}>
      <button className="secondary" onClick={() => setOpen(true)}><Icon name="save" filled={!!saved.length} /> Saved stories ({saved.length})</button>
    </PageHead>
    {!valid ? <Message title="Choose a valid edition date" level={2} />
      : edition.state === "loading" ? <Bones rows={1} height={350} label="Loading stories" />
      : edition.state === "error" ? <Message title="Stories didn’t load" level={2} onRetry={edition.retry} busy={edition.refreshing} />
      : !paper || !paper.stories.length ? <Message title="No stories for this date" level={2}>{paper?.reason ?? "Choose another edition to browse stories."}</Message>
      : !story ? <Message title="This story is unavailable" level={2} action={<Link className="link" to={readerPath(date)}>Browse this edition</Link>} />
      : <Article paper={paper} story={story} />}
    {valid && <Link className="link my-6" to={`/daily?date=${date}`}>Front page · {formatDay(date)}</Link>}
    {open && <SavedDialog onClose={() => setOpen(false)} />}
  </>
}

const sizes = [
  { value: 17, label: "A−", title: "Small text" },
  { value: 21, label: "A", title: "Standard text" },
  { value: 26, label: "A+", title: "Large text" },
]

const SIZE_KEY = "netball.reader-size.v1"

function preferredSize() {
  try {
    const pixels = Number(localStorage.getItem(SIZE_KEY))
    return sizes.find(size => size.value === pixels)?.value ?? 21
  } catch { return 21 }
}

export function Article({ paper, story }: { paper: Paper; story: Story }) {
  const [size, setSize] = useState(preferredSize)
  const [proof, setProof] = useState(false)
  const heading = useRef<HTMLHeadingElement>(null)
  const saved = useSavedStories()
  const toast = useToast()
  const { edition } = paper
  const { id, figure, playerId, playerName, game } = story
  const item = { edition, id, title: story.headline, place: story.place }
  const active = saved.some(entry => sameStory(entry, item))
  const day = game?.gameDate ?? paper.gameDate
  const season = seasonOf(new Date(day + "T12:00:00Z"))
  const team = story.teamId && season >= FIRST_SEASON ? identityIn(story.teamId, season) : null
  const others = paper.stories.filter(other => other.id !== id)

  useEffect(() => {
    setProof(false)
    heading.current?.focus({ preventScroll: true })
    window.scrollTo(0, 0)
  }, [edition, id])

  function resize(value: number) {
    setSize(value)
    try { localStorage.setItem(SIZE_KEY, String(value)) } catch { /* Keep the current view usable. */ }
  }

  function toggle() {
    const ok = writeSaved(active ? saved.filter(entry => !sameStory(entry, item)) : [item, ...saved])
    toast({ text: !ok ? "This browser couldn’t update saved stories." : active ? "Story removed." : "Story saved." })
  }

  return <div className="reading" data-size={size}>
    <article>
      {figure && <Poster teamId={story.teamId} value={figure.value} label={figure.label} caption={figure.line} />}
      <div className="flex flex-wrap items-center justify-between gap-3 my-4">
        <p className="kicker">{[team?.fullName ?? story.place, formatDay(day)].filter(Boolean).join(" / ")}</p>
        <Segments label="Text size" options={sizes} value={size} onChange={resize} />
      </div>
      <h2 ref={heading} tabIndex={-1}>{story.headline}</h2>
      <div className="copy" style={{ fontSize: size }}>
        {[story.deck, ...story.body].filter(Boolean).map((paragraph, i) => <p key={i}>{prose(paragraph)}</p>)}
        {story.resultText && <p>{story.resultText}</p>}
      </div>
      <div className="flex flex-wrap gap-2">
        <button className="secondary" aria-pressed={active} onClick={toggle}><Icon name="save" filled={active} /> {active ? "Saved" : "Save"}</button>
        {story.evidence && <button className="primary" onClick={() => setProof(true)}>See the evidence <Icon name="right" /></button>}
        {playerId !== null && playerName && <>
          <Link className="secondary" to={comparePath({ id: playerId, name: playerName })}>Compare players</Link>
          <Link className="secondary" to={playerPath(playerId, playerName)}>Player history</Link>
        </>}
        {game && <Link className="secondary" to={gamePath(game)}>The game</Link>}
      </div>
      <ScoringSplit key={id} story={story} day={day} />
      {proof && story.evidence && <EvidenceDialog story={story} onClose={() => setProof(false)} />}
    </article>
    <aside>
      {others.length > 0 && <>
        <h2>Also in this edition</h2>
        {others.map(other => <Link className="clipping" key={other.id} to={readerPath(edition, other.id)}>
          {other.figure && <Poster small teamId={other.teamId} value={other.figure.value} label={other.figure.label} />}
          <span>
            <span className="kicker">{[story.related.includes(other.id) && "Related story", other.place].filter(Boolean).join(" / ")}</span>
            <span className="brief-title">{other.headline}</span>
          </span>
          <Icon name="right" />
        </Link>)}
      </>}
      <details className="plot-data" key={id}>
        <summary>About this edition</summary>
        <p>{formatDay(edition)} · Games of {formatDay(paper.gameDate)}</p>
        {paper.note && <p>{paper.note}</p>}
        {story.sources.length > 0 && <p>Sources · {story.sources.join(" ")}</p>}
      </details>
    </aside>
  </div>
}
