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
  const stories = issue.articles.filter(article => article.decision === "qualified")
  return <main key={issue.date}>
    <header>
      <time dateTime={issue.date}>{issue.date}</time>
      <h1>Reading Room</h1>
      {stories.length > 0
        ? <p>{stories.length} {stories.length === 1 ? "article" : "articles"} · Select a headline to read</p>
        : <p>No qualifying articles for this issue.</p>}
    </header>
    {stories.map(story => <details key={story.id} id={story.id}>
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
    </details>)}
    {stories.length > 0 && <a href="#top">Back to top</a>}
  </main>
}
