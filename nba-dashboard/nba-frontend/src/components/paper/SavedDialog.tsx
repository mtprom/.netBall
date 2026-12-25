import { useState } from "react"
import { Link } from "react-router-dom"
import { readerPath } from "../../lib/links"
import { readSaved, restoreStories, useSavedStories, writeSaved, type SavedStory } from "../../lib/saved-stories"
import Dialog from "./Dialog"

export default function SavedDialog({ onClose }: { onClose: () => void }) {
  const saved = useSavedStories()
  const [confirm, setConfirm] = useState<{ list: SavedStory[]; date: string } | null>(null)
  const [cleared, setCleared] = useState<SavedStory[] | null>(null)
  const [failed, setFailed] = useState(false)

  const dates = [...new Set(saved.map(story => story.edition))]
  const pending = confirm?.list === saved ? confirm.date : null

  function update(next: SavedStory[], undo: SavedStory[] | null) {
    const ok = writeSaved(next)
    setFailed(!ok)
    if (ok) {
      setCleared(undo)
      setConfirm(null)
    }
  }

  return (
    <Dialog title="Saved stories" onClose={onClose}>
      {saved.length === 0 ? (
        <div className="py-3">
          <h3>Your reading list is empty.</h3>
          <p className="copy">Stories you save stay on this device.</p>
          <Link className="link" to="/reading-room" onClick={onClose}>Browse stories</Link>
        </div>
      ) : (
        <ul className="rows">{saved.map(story => (
          <li key={JSON.stringify([story.edition, story.id])}>
            <Link className="block py-3 break-words" to={readerPath(story.edition, story.id)} onClick={onClose}>
              <p className="kicker">{[story.place, story.edition].filter(Boolean).join(" / ")}</p>
              <h3>{story.title}</h3>
            </Link>
          </li>
        ))}</ul>
      )}
      {failed && <p role="alert">This browser couldn’t update saved stories.</p>}
      {cleared ? <div role="status">
        Saved stories cleared. <button className="link" autoFocus onClick={() => update(restoreStories(readSaved(), cleared), null)}>Undo</button>
      </div> : pending !== null ? <div>
        <p>Clear saved stories from the {pending} edition on this device?</p>
        <button className="secondary mr-2" autoFocus onClick={() => setConfirm(null)}>Cancel</button>
        <button className="primary" onClick={() => update(saved.filter(s => s.edition !== pending), saved.filter(s => s.edition === pending))}>Confirm clear</button>
      </div> : dates.map(date => (
        <button key={date} className="link block py-2" onClick={() => setConfirm({ list: saved, date })}>
          Clear saved stories{dates.length > 1 && " from " + date}
        </button>
      ))}
    </Dialog>
  )
}
