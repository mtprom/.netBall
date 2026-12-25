import { Link } from "react-router-dom"
import type { Story } from "../../types/daily"
import { prose } from "../../lib/format"
import { gamePath, playerPath } from "../../lib/links"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"
import { matchLine } from "../results/results"

export function StoryDialog({ story, onClose, onEvidence }: { story: Story; onClose: () => void; onEvidence: () => void }) {
  return (
    <Dialog title={story.headline} wide onClose={onClose}>
      <p className="kicker">{story.place}{story.game && ` / ${matchLine(story.game)}`}</p>
      {[story.deck, ...story.body].filter(Boolean).map(paragraph => <p key={paragraph} className="copy">{prose(paragraph)}</p>)}
      <div className="flex flex-wrap gap-2.5 pt-2">
        {story.evidence && <button type="button" className="primary" onClick={onEvidence}>See the evidence <Icon name="right" /></button>}
        {story.playerId !== null && story.playerName && <Link className="secondary" to={playerPath(story.playerId, story.playerName)} onClick={onClose}>Player profile</Link>}
        {story.game && <Link className="secondary" to={gamePath(story.game)} onClick={onClose}>The game</Link>}
      </div>
    </Dialog>
  )
}

export function EvidenceDialog({ story, onClose }: { story: Story; onClose: () => void }) {
  return (
    <Dialog title="The evidence" wide onClose={onClose}>
      <EvidenceTable story={story} />
      {story.playerId !== null && story.playerName && <Link className="primary mt-5" to={playerPath(story.playerId, story.playerName)} onClick={onClose}>Player profile <Icon name="right" /></Link>}
    </Dialog>
  )
}

export function EvidenceTable({ story }: { story: Story }) {
  const evidence = story.evidence
  if (!evidence) return <p className="copy">No evidence table came with this story.</p>
  return (
    <>
      <p className="kicker">{evidence.title}</p>
      <p className="copy">{evidence.sample}</p>
      <div className="scroll-x" tabIndex={0} role="region" aria-label={evidence.title}>
        <table className="ledger">
          <thead><tr>{evidence.columns.map(column => <th key={column} scope="col">{column}</th>)}</tr></thead>
          <tbody>{evidence.rows.map((row, i) => (
            <tr key={i}>{row.map((cell, j) => j === 0 ? <th key={j} scope="row">{cell}</th> : <td key={j} className={j === evidence.strong ? "strong" : undefined}>{cell}</td>)}</tr>
          ))}</tbody>
        </table>
      </div>
      {story.sources.length > 0 && <p className="mt-4"><small>{story.sources.join(" ")}</small></p>}
    </>
  )
}
