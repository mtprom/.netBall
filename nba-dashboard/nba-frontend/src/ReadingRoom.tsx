export type Issue = {
  date: string
  articles: {
    id: string
    headline: string
    body: string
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
    </details>)}
    {stories.length > 0 && <a href="#top">Back to top</a>}
  </main>
}
