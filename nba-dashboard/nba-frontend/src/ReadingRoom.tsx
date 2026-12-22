export type Issue = {
  date: string
  articles: {
    id: string
    headline: string
    body: string
    evidence?: { label: string, figures: string[], source: string }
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
          <p>Source · {story.evidence.source}</p>
        </details>}
    </details>)}
    {stories.length > 0 && <a href="#top">Back to top</a>}
  </main>
}
