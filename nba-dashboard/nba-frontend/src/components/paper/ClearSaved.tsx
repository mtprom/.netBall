import { useEffect, useState } from "react"
import { readSaved, restoreStories, sameStory, useSavedStories, writeSaved, type SavedStory } from "../../lib/saved-stories"

/** Clears the reading list at once and offers it back until the reader saves something again. */
export default function ClearSaved() {
  const saved = useSavedStories()
  const [cleared, setCleared] = useState<SavedStory[]>([])
  const [failed, setFailed] = useState(false)

  // A newer choice about a story outranks undoing the clear.
  useEffect(() => {
    setCleared(old => old.length ? old.filter(item => !saved.some(entry => sameStory(entry, item))) : old)
  }, [saved])

  function write(items: SavedStory[], undoable: SavedStory[]) {
    const done = writeSaved(items)
    setFailed(!done)
    if (done) setCleared(undoable)
  }

  return <>
    {failed && <p role="alert">Couldn’t update saved stories. Check browser storage.</p>}
    {cleared.length > 0
      ? <p role="status">Cleared {cleared.length} saved {cleared.length === 1 ? "story" : "stories"}. <button className="link" autoFocus onClick={() => write(restoreStories(readSaved(), cleared), [])}>Undo</button></p>
      : saved.length > 0 && <button className="link" onClick={() => write([], saved)}>Clear saved list</button>}
  </>
}
