import { useEffect, useId, useRef, useState } from "react"
import { flushSync } from "react-dom"
import { readSaved, restoreStories, sameStory, useSavedStories, writeSaved, type SavedStory } from "../../lib/saved-stories"

export default function ClearSaved({ date, legacyCount = 0 }: { date?: string; legacyCount?: number }) {
  const question = useId()
  const saved = useSavedStories()
  const [confirm, setConfirm] = useState<SavedStory[] | null>(null)
  const [cleared, setCleared] = useState<SavedStory[]>([])
  const [failed, setFailed] = useState(false)
  const [notice, setNotice] = useState("")
  const button = useRef<HTMLButtonElement>(null)
  const scope = (item: SavedStory) => !date || item.edition === date
  const items = saved.filter(scope)
  const count = items.length + legacyCount

  // A newer choice about a story outranks undoing the clear.
  useEffect(() => {
    setCleared(old => old.length ? old.filter(item => !saved.some(entry => sameStory(entry, item))) : old)
  }, [saved])

  function cancel() {
    flushSync(() => setConfirm(null))
    button.current?.focus()
  }

  function clear() {
    if (!writeSaved(saved.filter(item => !scope(item)))) return setFailed(true)
    setCleared(items)
    setNotice(`Cleared ${items.length} saved ${items.length === 1 ? "story" : "stories"}.`)
    setConfirm(null)
    setFailed(false)
  }

  function undo() {
    if (!writeSaved(restoreStories(readSaved(), cleared))) return setFailed(true)
    flushSync(() => {
      setFailed(false)
      setNotice("Saved stories restored.")
      setCleared([])
    })
    button.current?.focus()
  }

  return <>
    <p role="status">{notice}</p>
    {failed && <p role="alert">Couldn’t update saved stories. Check browser storage.</p>}
    {cleared.length > 0 ? <button className="link" autoFocus onClick={undo}>Undo</button>
      : count > 0 && (confirm === saved ? <div role="group" aria-labelledby={question}
        onKeyDown={event => { if (event.key === "Escape") { event.preventDefault(); cancel() } }}>
        <p id={question}>Clear {count} saved {count === 1 ? "story" : "stories"} {date ? "in this issue" : "in this list"}?</p>
        <button className="secondary mr-2" autoFocus aria-describedby={question} onClick={cancel}>Keep them</button>
        <button className="primary" onClick={clear}>Confirm clear</button>
      </div> : <button className="link" disabled={legacyCount > 0} ref={button} onClick={() => setConfirm(saved)}>Clear saved list</button>)}
  </>
}
