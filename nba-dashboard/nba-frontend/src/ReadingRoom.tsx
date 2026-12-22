import { useState } from "react"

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
    evidence?: { label: string, figures: string[], source: string, scoring?: Scoring }
    decision: "qualified" | "below-threshold"
  }[]
}

export function ReadingRoom({ issue }: { issue: Issue }) {
  return <DatedRoom key={issue.date} issue={issue} />
}

function DatedRoom({ issue }: { issue: Issue }) {
  const stories = issue.articles.filter(article => article.decision === "qualified")
  const keyFor = (id: string) => `netball:reading-room:${issue.date}:${id}`
  const [saved, setSaved] = useState(() => {
    try {
      return stories.map(story => story.id).filter(id => localStorage.getItem(keyFor(id)) === "1")
    } catch {
      return []
    }
  })
  const [error, setError] = useState<string | null>(null)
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
    } catch {
      setError(id)
    }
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
        ? <p>{stories.length} {stories.length === 1 ? "article" : "articles"} · Select a headline to read</p>
        : <p>No qualifying articles for this issue.</p>}
      {bookmarks.length > 0 && <nav aria-label="Saved articles">
        <strong>Saved in this issue</strong>
        {bookmarks.map(story => <button key={story.id} onClick={() => reopen(story.id)}>
          {story.headline}
        </button>)}
      </nav>}
    </header>
    {stories.map(story => <details key={story.id} id={"story-" + story.id}>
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
      <button onClick={() => toggle(story.id)}>
        {saved.includes(story.id) ? "Remove from saved" : "Save article"}
      </button>
      {error === story.id && <p role="alert">Couldn’t update saved articles. Check browser storage.</p>}
      <a href="#issue">Back to {issue.date} issue</a>
    </details>)}
    {stories.length > 0 && <a href="#top">Back to top</a>}
  </main>
}
