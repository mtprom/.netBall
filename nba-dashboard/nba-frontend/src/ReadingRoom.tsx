import { useRef, useState } from "react"
import { flushSync } from "react-dom"

type Scoring = { player: string, team: string, points: number, total: number }

function ScoringComparison({ player, team, points, total }: Scoring) {
  const [share, setShare] = useState(false)
  if (!Number.isInteger(total) || total <= 0 || !Number.isInteger(points) || points < 0 || points > total) return null

  function row(label: string, score: number) {
    const percent = 100 * score / total
    return <div>
      <span>{label}</span>
      <strong>{share ? percent.toFixed(1) + "%" : score + " points"}</strong>
      <i aria-hidden="true" style={{ width: percent + "%" }} />
    </div>
  }

  return <section aria-label="Scoring comparison">
    <label>
      <input type="checkbox" checked={share} onChange={event => setShare(event.target.checked)} />
      Show share of team points
    </label>
    <div aria-live="polite" aria-atomic="true">
      {row(player, points)}
      {row(team + " teammates", total - points)}
    </div>
  </section>
}

export type Issue = {
  date: string
  articles: {
    id: string
    headline: string
    body: string
    game?: { id: string, result: string }
    evidence?: { label: string, figures: string[], source: string, scoring?: Scoring }
    decision: "qualified" | "below-threshold"
  }[]
}

const count = (n: number) => `${n} ${n === 1 ? "article" : "articles"}`

const textSizes = [["Standard", "1em"], ["Large", "1.2em"], ["Larger", "1.4em"]] as const
type TextSize = typeof textSizes[number][0]
const textKey = "netball:reading-room-text"

export function ReadingRoom({ issue }: { issue: Issue }) {
  const [text, setText] = useState<TextSize>(() => {
    try {
      const stored = localStorage.getItem(textKey)
      return textSizes.find(([name]) => name === stored)?.[0] ?? "Standard"
    } catch {
      return "Standard"
    }
  })

  function resize(name: TextSize) {
    setText(name)
    try {
      localStorage.setItem(textKey, name)
    } catch {
      // The size still applies until the page closes.
    }
  }

  return <DatedRoom key={issue.date} issue={issue} text={text} resize={resize} />
}

function DatedRoom({ issue, text, resize }: { issue: Issue, text: TextSize, resize: (name: TextSize) => void }) {
  const stories = issue.articles.filter(article => article.decision === "qualified")
  const keyFor = (id: string) => `netball:reading-room:${issue.date}:${id}`
  function stored() {
    try {
      return stories.map(story => story.id).filter(id => localStorage.getItem(keyFor(id)) === "1")
    } catch {
      return null
    }
  }
  const [saved, setSaved] = useState(() => stored() ?? [])
  const [error, setError] = useState<string | null>(null)
  const [confirming, setConfirming] = useState(false)
  const [cleared, setCleared] = useState<string[]>([])
  const [notice, setNotice] = useState("")
  const [listError, setListError] = useState(false)
  const clearButton = useRef<HTMLButtonElement>(null)
  const undoButton = useRef<HTMLButtonElement>(null)
  const bookmarks = stories.filter(story => saved.includes(story.id))

  function toggle(id: string) {
    try {
      if (saved.includes(id)) {
        localStorage.removeItem(keyFor(id))
        setSaved(saved.filter(item => item !== id))
      } else {
        localStorage.setItem(keyFor(id), "1")
        setSaved([...saved, id])
      }
      setError(null)
      setListError(false)
      setConfirming(false)
      // A newer choice about this article outranks undoing the clear.
      const undoable = cleared.filter(item => item !== id)
      setCleared(undoable)
      if (undoable.length === 0) setNotice("")
    } catch {
      setError(id)
    }
  }

  // Storage can fail partway, so show what it holds instead of what was asked for.
  function change(ids: string[], write: (key: string) => void) {
    let failed = false
    try {
      ids.forEach(id => write(keyFor(id)))
    } catch {
      failed = true
    }
    const now = stored() ?? saved
    setSaved(now)
    setListError(failed)
    return now
  }

  function askToClear(open: boolean) {
    flushSync(() => setConfirming(open))
    if (!open) clearButton.current?.focus()
  }

  function clearSaved() {
    flushSync(() => {
      const ids = bookmarks.map(story => story.id)
      const now = change(ids, key => localStorage.removeItem(key))
      const gone = ids.filter(id => !now.includes(id))
      setConfirming(false)
      if (gone.length === 0) return
      setCleared(gone)
      setNotice(`Cleared ${count(gone.length)} from this issue.`)
    })
    const next = undoButton.current ?? clearButton.current
    next?.focus()
  }

  function undoClear() {
    flushSync(() => {
      const now = change(cleared, key => localStorage.setItem(key, "1"))
      const back = cleared.filter(id => now.includes(id))
      setCleared(cleared.filter(id => !now.includes(id)))
      if (back.length > 0) setNotice(`Restored ${count(back.length)}.`)
    })
    clearButton.current?.focus()
  }

  function reopen(id: string) {
    const article = document.getElementById("story-" + id)
    if (article instanceof HTMLDetailsElement) {
      article.open = true
      article.querySelector("summary")?.focus()
      article.scrollIntoView()
    }
  }

  return <main>
    <header>
      <time dateTime={issue.date}>{issue.date}</time>
      <h1 tabIndex={-1} id="issue">Reading Room</h1>
      {stories.length > 0
        ? <p>{count(stories.length)} · Select a headline to read</p>
        : <p>No qualifying articles for this issue.</p>}
      {bookmarks.length > 0 && <nav aria-label="Saved articles">
        <strong>Saved in this issue</strong>
        {bookmarks.map(story => <button key={story.id} onClick={() => reopen(story.id)}>
          {story.headline}
        </button>)}
      </nav>}
      {bookmarks.length > 0 && !confirming &&
        <button ref={clearButton} onClick={() => askToClear(true)}>Clear saved list</button>}
      {bookmarks.length > 0 && confirming &&
        <div role="group" aria-labelledby="clear-question"
          onKeyDown={event => { if (event.key === "Escape") askToClear(false) }}>
          <p id="clear-question">Clear {count(bookmarks.length)} saved in this issue?</p>
          <button autoFocus aria-describedby="clear-question" onClick={() => askToClear(false)}>Keep them</button>
          <button onClick={clearSaved}>Clear</button>
        </div>}
      <p role="status">{notice}</p>
      {cleared.length > 0 && <button ref={undoButton} onClick={undoClear}>Undo</button>}
      {listError && <p role="alert">Couldn’t update the whole saved list. Check browser storage.</p>}
      {stories.length > 0 && <fieldset>
        <legend>Article text</legend>
        {textSizes.map(([name]) => <label key={name}>
          <input type="radio" name="text-size" value={name} checked={text === name} onChange={() => resize(name)} />
          {name}
        </label>)}
      </fieldset>}
    </header>
    <div style={{ fontSize: textSizes.find(([name]) => name === text)?.[1] }}>
      {stories.map(story => {
        const related = stories.filter(other => other !== story && story.game && other.game?.id === story.game.id)
        return <details key={story.id} id={"story-" + story.id}>
          <summary>{story.headline}</summary>
          <p>{story.body}</p>
          {story.evidence?.label.trim() && story.evidence.source.trim() &&
            story.evidence.figures.length > 0 && story.evidence.figures.every(line => line.trim()) &&
            <details>
              <summary>{story.evidence.label}</summary>
              <ul>{story.evidence.figures.map(line => <li key={line}>{line}</li>)}</ul>
              {story.evidence.scoring && <ScoringComparison {...story.evidence.scoring} />}
              <p>Source · {story.evidence.source}</p>
            </details>}
          {story.game && related.length > 0 && <nav aria-label={"More from " + story.game.result}>
            <strong>More from {story.game.result}</strong>
            {related.map(other => <button key={other.id} onClick={() => reopen(other.id)}>{other.headline}</button>)}
          </nav>}
          <button onClick={() => toggle(story.id)}>
            {saved.includes(story.id) ? "Remove from saved" : "Save article"}
          </button>
          {error === story.id && <p role="alert">Couldn’t update saved articles. Check browser storage.</p>}
          <a href="#issue">Back to {issue.date} issue</a>
        </details>
      })}
    </div>
    {stories.length > 0 && <a href="#top">Back to top</a>}
  </main>
}
