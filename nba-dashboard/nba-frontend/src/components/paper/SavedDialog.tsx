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
        </div>
      ) : (
        <ul className="rows">{saved.map(story => <li key={story.id} className="py-3"><p className="kicker">{story.place}</p><h3>{story.title}</h3></li>)}</ul>
      )}
    </Dialog>
  )
}
