import { useState } from "react"
import { Link } from "react-router-dom"
import { getTeamTone, TEAM_INFO } from "../../data/teams"
import { formatDay, prose } from "../../lib/format"
import type { Paper, Story } from "../../types/daily"
import { canDraw, ScoringArt } from "../ScoringArt"
import Icon from "../paper/Icon"
import Poster from "../paper/Poster"
import TeamMark from "../paper/TeamMark"
import { abbr, finalLabel } from "../results/results"
import { EvidenceDialog, StoryDialog } from "./StoryDialogs"

/** Sets the last sentence of a two-part headline in the accent italic. */
function Headline({ text }: { text: string }) {
  const at = text.search(/[.!?] (?=\S+)/)
  if (at < 0) return <>{text}</>
  return <>{text.slice(0, at + 2)}<em>{text.slice(at + 2)}</em></>
}

const caption = (story: Story) => [story.playerName, story.figure?.line].filter(Boolean).join("  ·  ")

export default function FrontPage({ paper, demo }: { paper: Paper; demo: boolean }) {
  const [open, setOpen] = useState<{ story: Story; view: "story" | "evidence" } | null>(null)
  const [lead, ...rest] = paper.stories
  const briefs = rest.slice(0, 2)
  // The demo has no edition bar, so its label carries the date.
  const label = demo ? `${["Fictional demo", paper.reconstructed && "Reconstructed"].filter(Boolean).join(" · ")} / ${paper.edition}` : ""
  const close = () => setOpen(null)

  if (!lead && (paper.schedule === "confirmedEmpty" || paper.schedule === "unconfirmed")) {
    const quiet = paper.schedule === "confirmedEmpty"
    const day = formatDay(paper.gameDate, { month: "long", day: "numeric", year: "numeric" })
    return (
      <article className="limited">
        {label && <p className="kicker">{label}</p>}
        <h1>{quiet ? "Quiet day" : "Schedule unavailable"}</h1>
        <p className="copy" role="status">{quiet ? `No NBA games were scheduled for ${day}.` : `We could not verify the NBA schedule for ${day} by the morning cutoff.`}</p>
        {quiet && <Link className="link mt-4" to="/history">Explore team history <Icon name="right" /></Link>}
      </article>
    )
  }

  if (!lead) {
    return (
      <article className="limited">
        {label && <p className="kicker">{label}</p>}
        <h1>{paper.status === "limited" ? "Limited edition" : "No lead story"}</h1>
        <p className="copy" role="status">{paper.reason ?? "No result met the bar for a lead in this edition."}</p>
        {paper.finals.length > 0 && <>
          <h2>Final scores · {paper.gameDate}</h2>
          <ul>{paper.finals.map((line, i) => <li key={i}>{line}</li>)}</ul>
        </>}
      </article>
    )
  }

  const { game, art } = lead
  const chart = art && lead.playerName && lead.teamId !== null && canDraw(art.graphic, art.scores) ? art : null
  const sides = game && [{ id: game.visitorTeamId, score: game.visitorScore }, { id: game.homeTeamId, score: game.homeScore }].sort((a, b) => b.score - a.score)
  return (
    <section className={briefs.length ? "front" : "front solo"} aria-label="Front page">
      <article className={lead.figure ? "lead" : "lead plain"}>
        <div className="lead-story">
          <p className="kicker">{[label, "The lead", lead.place].filter(Boolean).join(" / ")}</p>
          <h1><Headline text={lead.headline} /></h1>
          {lead.deck && <p className="copy">{prose(lead.deck)}</p>}
          {sides ? (
            <p className="lead-result">
              {sides.map(side => <span key={side.id}><TeamMark id={side.id} size={27} />{abbr(side.id)} <b>{side.score}</b></span>)}
              <small className="kicker quiet">{finalLabel(game)}</small>
            </p>
          ) : lead.resultText && <p className="lead-result"><b>{lead.resultText}</b></p>}
          {(lead.body.length > 0 || lead.evidence) && (
            <div className="lead-actions">
              <button type="button" className="primary" onClick={() => setOpen({ story: lead, view: "story" })}>Read the story <Icon name="right" /></button>
              {lead.evidence && <button type="button" className="secondary" onClick={() => setOpen({ story: lead, view: "evidence" })}>See the evidence</button>}
            </div>
          )}
          {!lead.evidence && lead.split && (
            <details className="plot-data">
              <summary>Behind the headline</summary>
              <p>{lead.split[0].value} points by the featured player + {lead.split[1].value} by teammates = {lead.split[0].value + lead.split[1].value} team points.</p>
              <p><small>{paper.gameDate} · Game {lead.gameId}</small></p>
            </details>
          )}
        </div>
        {lead.figure && (
          <div className="lead-art">
            <Poster teamId={lead.teamId} value={lead.figure.value} label={lead.figure.label} caption={caption(lead)} split={lead.split} />
            {chart && <ScoringArt graphic={chart.graphic} evidence={{ player: lead.playerName!, team: TEAM_INFO[lead.teamId!]?.abbreviation ?? "", date: formatDay(paper.gameDate, { month: "short", day: "numeric", year: "numeric" }), color: getTeamTone(lead.teamId!).ground, scores: chart.scores }} />}
          </div>
        )}
      </article>
      {briefs.length > 0 && (
        <aside className="briefs" aria-label="Also in this edition">
          {briefs.map(story => (
            <button key={story.id} type="button" className="brief" onClick={() => setOpen({ story, view: "story" })}>
              {story.figure
                ? <Poster small teamId={story.teamId} value={story.figure.value} label={story.figure.label} />
                : <span className="brief-block" style={{ background: getTeamTone(story.teamId ?? 0).ground }} />}
              <span>
                <span className="kicker">{story.place}</span>
                <span className="brief-title" role="heading" aria-level={2}>{story.headline}</span>
                {story.game
                  ? <small>{abbr(story.game.visitorTeamId)} {story.game.visitorScore}, {abbr(story.game.homeTeamId)} {story.game.homeScore}</small>
                  : story.resultText && <small>{story.resultText}</small>}
              </span>
            </button>
          ))}
        </aside>
      )}
      {open?.view === "story" && <StoryDialog story={open.story} onClose={close} onEvidence={() => setOpen({ story: open.story, view: "evidence" })} />}
      {open?.view === "evidence" && <EvidenceDialog key="evidence" story={open.story} onClose={close} />}
    </section>
  )
}
