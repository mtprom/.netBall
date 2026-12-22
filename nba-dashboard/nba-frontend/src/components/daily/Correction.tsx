import type { Paper } from "../../types/daily"

const when = new Intl.DateTimeFormat("en-US", { timeZone: "America/Chicago", dateStyle: "long", timeStyle: "short" })

/** Says what a correction changed and links the corrected and original issues. */
export default function Correction({ paper, onRevision }: { paper: Paper; onRevision: (revision: number | null) => void }) {
  const { revision } = paper
  if (!revision) return null
  if (revision.number < revision.latest) {
    return (
      <aside className="correction" aria-label="Edition history">
        <p><b>{revision.number === 1 ? "Original issue" : `Revision ${revision.number}`}.</b> A later correction replaced this version.</p>
        <button type="button" className="link" onClick={() => onRevision(null)}>View corrected issue</button>
      </aside>
    )
  }
  if (!revision.correction) return null
  const { at, reason, facts } = revision.correction
  return (
    <aside className="correction" aria-label="Correction">
      <p><b>Correction.</b> {reason} {facts} <small><time dateTime={at}>{when.format(new Date(at))} CT</time></small></p>
      {revision.number > 1 && <button type="button" className="link" onClick={() => onRevision(1)}>View original issue</button>}
    </aside>
  )
}
