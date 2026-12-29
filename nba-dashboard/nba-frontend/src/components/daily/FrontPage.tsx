import { useState, type ReactNode } from "react"
import { Link } from "react-router-dom"
import { abbr, getTeamTone, TEAM_INFO } from "../../data/teams"
import { formatDay, longestWord, prose } from "../../lib/format"
import type { Paper, Result, Story } from "../../types/daily"
import { canDraw, ScoringArt } from "../ScoringArt"
import Icon from "../paper/Icon"
import PhotoCredit from "../paper/PhotoCredit"
import Poster from "../paper/Poster"
import TeamMark from "../paper/TeamMark"
import { finalLabel } from "../results/results"
import { usePortrait } from "../../hooks/usePortrait"
import { identityIn } from "../../lib/franchise"
import { readerPath } from "../../lib/links"
import { seasonOf } from "../../lib/season"
import { EvidenceDialog } from "./StoryDialogs"

/** Sets the last sentence of a two-part headline in the accent italic. */
function Headline({ text }: { text: string }) {
  const at = text.search(/[.!?] (?=\S+)/)
  if (at < 0) return <>{text}</>
  return <>{text.slice(0, at + 2)}<em>{text.slice(at + 2)}</em></>
}

/** What to say when last night brought no story. */
function quietWords(paper: Paper): [title: string, text: string] {
  const day = formatDay(paper.gameDate, { month: "long", day: "numeric", year: "numeric" })
  if (paper.schedule === "confirmedEmpty") return ["Quiet day", `No NBA games were scheduled for ${day}.`]
  if (paper.schedule === "unconfirmed") return ["Schedule unavailable", `We could not verify the NBA schedule for ${day} by the morning cutoff.`]
  return [paper.status === "limited" ? "Limited edition" : "No lead story", paper.reason ?? "No result met the bar for a lead in this edition."]
}

/** A score line under the team names of its day. */
function sides({ gameDate, ...game }: Result) {
  const season = seasonOf(new Date(`${gameDate}T12:00:00Z`))
  const side = (id: number, score: number) => ({ id, score, name: identityIn(id, season)?.abbreviation ?? abbr(id) })
  return [side(game.visitorTeamId, game.visitorScore), side(game.homeTeamId, game.homeScore)]
}

const shortDay = (day: string) => formatDay(day, { month: "short", day: "numeric", year: "numeric" })

export default function FrontPage({ paper, demo, edition }: { paper: Paper; demo: boolean; edition?: string }) {
  const { stories, onThisDay } = paper
  // The demo has no edition bar, so its label carries the date.
  const label = demo ? `${["Fictional demo", paper.reconstructed && "Reconstructed"].filter(Boolean).join(" · ")} / ${paper.edition}` : ""
  const path = (id: string) => (demo ? null : readerPath(paper.edition, id))
  const [title, text] = quietWords(paper)
  const finals = stories.length === 0 && paper.finals.length > 0 && <>
    <h2>Final scores · {paper.gameDate}</h2>
    <ul>{paper.finals.map((line, i) => <li key={i}>{line}</li>)}</ul>
  </>
  const note = paper.note && <p className="my-3"><small>{paper.note}</small></p>

  if (stories.length === 0 && !onThisDay) {
    return (
      <article className="limited">
        {label && <p className="kicker">{label}</p>}
        <h1>{title}</h1>
        <p className="copy" role="status">{text}</p>
        {note}
        {paper.schedule === "confirmedEmpty" && <Link className="link mt-4" to="/history">Explore team history <Icon name="right" /></Link>}
        {finals}
      </article>
    )
  }

  if (stories.length === 0 && onThisDay) {
    return (
      <>
        <p className="copy pt-6" role="status">{text}</p>
        {note}
        <section className="front solo" aria-label="Front page">
          <Lead story={onThisDay} kicker={[label, "On this day", onThisDay.place]} path={path(onThisDay.id)} />
        </section>
        {finals && <div className="limited">{finals}</div>}
      </>
    )
  }

  const [lead, ...rest] = stories
  const briefs = rest.slice(0, 2)
  return (
    <>
      <section className={briefs.length ? "front" : "front solo"} aria-label="Front page">
        <Lead story={lead} kicker={[label, edition ?? "The lead", lead.place]} path={path(lead.id)} day={paper.gameDate}>{note}</Lead>
        {briefs.length > 0 && (
          <aside className="briefs" aria-label="Also in this edition">
            {briefs.map(story => <Brief key={story.id} story={story} path={path(story.id)} />)}
          </aside>
        )}
      </section>
      {onThisDay && (
        <Opens className="this-day" path={path(onThisDay.id)}>
          <span className="brief-title" role="heading" aria-level={2}>{onThisDay.headline}</span>
          <ScoreLine story={onThisDay} />
        </Opens>
      )}
    </>
  )
}

/** A smaller story. The credit's links sit outside the card, which is itself a link. */
function Brief({ story, path }: { story: Story; path: string | null }) {
  const [portrait, dropPortrait] = useStoryPortrait(story)
  return (
    <div className="brief-item">
      <Opens className="brief" path={path}>
        {story.figure
          ? <Poster small teamId={story.teamId} value={story.figure.value} label={story.figure.label} portrait={portrait} onLost={dropPortrait} />
          : <span className="brief-block" style={{ background: getTeamTone(story.teamId ?? 0).ground }} />}
        <span>
          <span className="kicker">{story.place}</span>
          <span className="brief-title" role="heading" aria-level={2}>{story.headline}</span>
          <ScoreLine story={story} />
        </span>
      </Opens>
      {portrait && <PhotoCredit portrait={portrait} />}
    </div>
  )
}

/** The portrait for a story's artwork. A story about no one player, or with no number to print, has none. */
function useStoryPortrait({ figure, playerId }: Story): ReturnType<typeof usePortrait> {
  const [portrait, onLost] = usePortrait(figure ? playerId : null)
  return [figure && playerId !== null ? portrait : null, onLost]
}

/** The demo has no reader to open. */
function Opens({ path, className, children }: { path: string | null; className: string; children: ReactNode }) {
  return path ? <Link className={className} to={path}>{children}</Link> : <div className={className}>{children}</div>
}

function ScoreLine({ story }: { story: Story }) {
  const line = story.game ? sides(story.game).map(side => `${side.name} ${side.score}`).join(", ") : story.resultText
  return line ? <small>{line}</small> : null
}

type LeadProps = { story: Story; kicker: string[]; path: string | null; day?: string; children?: ReactNode }

/** The big story. Without a `day` it is from an earlier year, and the score says when. */
function Lead({ story, kicker, path, day, children }: LeadProps) {
  const [open, setOpen] = useState(false)
  const [portrait, dropPortrait] = useStoryPortrait(story)
  const { game, art } = story
  const chart = day && art && story.playerName && story.teamId !== null && canDraw(art.graphic, art.scores) ? {
    graphic: art.graphic,
    evidence: {
      player: story.playerName, team: TEAM_INFO[story.teamId]?.abbreviation ?? "", color: getTeamTone(story.teamId).ground,
      date: shortDay(day), scores: art.scores,
    },
  } : null
  return (
    <article className={story.figure ? "lead" : "lead plain"}>
      <div className="lead-story">
        <p className="kicker">{kicker.filter(Boolean).join(" / ")}</p>
        <h1 style={{ ["--longest" as string]: longestWord(story.headline), ["--letters" as string]: story.headline.length }}><Headline text={story.headline} /></h1>
        {story.deck && <p className="copy">{prose(story.deck)}</p>}
        {game ? (
          <p className="lead-result">
            {sides(game).sort((a, b) => b.score - a.score).map(side => <span key={side.id}><TeamMark id={side.id} size={27} />{side.name} <b>{side.score}</b></span>)}
            <small className="kicker quiet">{day ? finalLabel(game) : `${finalLabel(game)} · ${shortDay(game.gameDate)}`}</small>
          </p>
        ) : story.resultText && <p className="lead-result"><b>{story.resultText}</b></p>}
        {story.lastTime && <p className="last-time"><b className="kicker">Last time this happened</b> {prose(story.lastTime)}</p>}
        {children}
        {path && (
          <div className="lead-actions">
            <Link className="primary" to={path}>{story.body.length ? "Read the story" : "Reading Room"} <Icon name="right" /></Link>
            {story.evidence && <button type="button" className="secondary" onClick={() => setOpen(true)}>See the evidence</button>}
          </div>
        )}
      </div>
      {story.figure && (
        <div className="lead-art">
          <Poster teamId={story.teamId} value={story.figure.value} label={story.figure.label} caption={story.playerName ?? ""} split={story.split} portrait={portrait} onLost={dropPortrait} />
          {portrait && <PhotoCredit portrait={portrait} />}
          {chart && <ScoringArt {...chart} />}
        </div>
      )}
      {open && <EvidenceDialog story={story} onClose={() => setOpen(false)} />}
    </article>
  )
}
