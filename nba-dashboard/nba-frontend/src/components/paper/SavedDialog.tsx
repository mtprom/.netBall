import ClearSaved from "./ClearSaved"
import { Link } from "react-router-dom"
import { readerPath } from "../../lib/links"
import { useSavedStories } from "../../lib/saved-stories"
import Dialog from "./Dialog"

export default function SavedDialog({ onClose }: { onClose: () => void }) {
  const saved = useSavedStories()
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
      <ClearSaved />
      <p className="mt-4"><small>Older bookmarks join this list when you open their edition in the Reading Room.</small></p>
    </Dialog>
  )
}
