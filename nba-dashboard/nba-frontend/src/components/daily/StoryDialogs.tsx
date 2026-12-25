import { Link } from "react-router-dom"
import type { Story } from "../../types/daily"
import { comparePath, playerPath } from "../../lib/links"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"

export function EvidenceDialog({ story, onClose }: { story: Story; onClose: () => void }) {
  return (
    <Dialog title="The evidence" wide onClose={onClose}>
      <EvidenceTable story={story} />
      {story.playerId !== null && story.playerName && <Link className="secondary mt-5 mr-2" to={comparePath({ id: story.playerId, name: story.playerName })} onClick={onClose}>Compare players</Link>}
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
