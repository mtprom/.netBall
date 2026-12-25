import { useEffect, useState, type ReactNode } from "react"
import ClearSaved from "./components/paper/ClearSaved"
import { importStories, legacyStories, sameStory, useSavedStories, writeSaved } from "./lib/saved-stories"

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
  /** Why there is nothing to read, when the schedule explains it. */
  empty?: string
  /** Final scores for an issue without articles. */
  finals?: { date: string, lines: string[] }
  articles: {
    id: string
    headline: string
    body: ReactNode
    place?: string
    related?: string[]
    game?: { id: string, result: string }
    evidence?: { label: string, figures: string[], source: string, scoring?: Scoring }
    decision: "qualified" | "below-threshold"
  }[]
}

const count = (n: number) => `${n} ${n === 1 ? "article" : "articles"}`

const textSizes = [["Standard", "1em"], ["Large", "1.2em"], ["Larger", "1.4em"]] as const
type TextSize = typeof textSizes[number][0]
const textKey = "netball:reading-room-text"

type RoomProps = {
  issue: Issue
  selected?: string | null
  select?: (id: string | null) => void
}

export function ReadingRoom({ issue, ...routing }: RoomProps) {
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

  return <DatedRoom key={issue.date} issue={issue} {...routing} text={text} resize={resize} />
}

function DatedRoom({ issue, text, resize, selected, select }: RoomProps & { text: TextSize, resize: (name: TextSize) => void }) {
  const stories = issue.articles.filter(article => article.decision === "qualified")
  const items = stories.map(({ id, headline, place }) => ({ edition: issue.date, id, title: headline, place: place ?? "" }))
  const saved = useSavedStories()
  const [pending, setPending] = useState(() => legacyStories(items))
  const [error, setError] = useState<string | null>(null)
  const bookmarks = stories.filter(story => [...saved, ...pending].some(item => item.edition === issue.date && item.id === story.id))

  useEffect(() => {
    if (pending.length && importStories(pending)) setPending([])
  }, [pending])

  useEffect(() => {
    if (!selected) return
    const summary = document.getElementById("story-" + selected)?.querySelector("summary")
    summary?.focus()
    summary?.scrollIntoView({ block: "nearest" })
  }, [selected])

  function toggle(id: string) {
    const item = items.find(entry => entry.id === id)!
    const rest = saved.filter(entry => !sameStory(entry, item))
    setError(writeSaved(rest.length === saved.length ? [item, ...saved] : rest) ? null : id)
  }

  function reopen(id: string) {
    if (select) return select(id)
    const article = document.getElementById("story-" + id)
    if (article instanceof HTMLDetailsElement) {
      article.open = true
      article.querySelector("summary")?.focus()
      article.scrollIntoView()
    }
  }

  return <section className="room">
    <header>
      <time dateTime={issue.date}>{issue.date}</time>
      <h1 tabIndex={-1} id="issue">Reading Room</h1>
      {stories.length > 0
        ? <p>{count(stories.length)} · Select a headline to read</p>
        : <p>{issue.empty ?? "No qualifying articles for this issue."}</p>}
      {bookmarks.length > 0 && <nav aria-label="Saved articles">
        <strong>Saved in this issue</strong>
        {bookmarks.map(story => <button key={story.id} onClick={() => reopen(story.id)}>
          {story.headline}
        </button>)}
      </nav>}
      {pending.length > 0 && typeof window !== "undefined" && <p role="alert">Couldn’t import older saves. Check browser storage and reload.</p>}
      <ClearSaved date={issue.date} legacyCount={pending.length} />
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
        const related = stories.filter(other => other !== story && (story.related?.includes(other.id) || (story.game && other.game?.id === story.game.id)))
        return <details key={story.id} id={"story-" + story.id} open={select ? selected === story.id : undefined}>
          <summary onClick={select ? event => {
            event.preventDefault()
            select(selected === story.id ? null : story.id)
          } : undefined}>{story.headline}</summary>
          {typeof story.body === "string" ? <p>{story.body}</p> : story.body}
          {story.evidence?.label.trim() && story.evidence.source.trim() &&
            story.evidence.figures.length > 0 && story.evidence.figures.every(line => line.trim()) &&
            <details>
              <summary>{story.evidence.label}</summary>
              <ul>{story.evidence.figures.map(line => <li key={line}>{line}</li>)}</ul>
              {story.evidence.scoring && <ScoringComparison {...story.evidence.scoring} />}
              <p>Source · {story.evidence.source}</p>
            </details>}
          {related.length > 0 && <nav aria-label="Related stories">
            <strong>{story.game && related.every(other => other.game?.id === story.game?.id) ? "More from " + story.game.result : "Related stories"}</strong>
            {related.map(other => <button key={other.id} onClick={() => reopen(other.id)}>{other.headline}</button>)}
          </nav>}
          <button className="secondary" disabled={pending.length > 0} onClick={() => toggle(story.id)}>
            {bookmarks.includes(story) ? "Remove from saved" : "Save article"}
          </button>
          {error === story.id && <p role="alert">Couldn’t update saved articles. Check browser storage.</p>}
          <a href="#issue" onClick={select ? event => {
            event.preventDefault()
            select(null)
            document.getElementById("issue")?.focus()
          } : undefined}>Back to {issue.date} issue</a>
        </details>
      })}
    </div>
    {stories.length === 0 && issue.finals && issue.finals.lines.length > 0 && <div className="limited">
      <h2>Final scores · {issue.finals.date}</h2>
      <ul>{issue.finals.lines.map((line, i) => <li key={i}>{line}</li>)}</ul>
    </div>}
    {!select && stories.length > 0 && <a href="#top">Back to top</a>}
  </section>
}
