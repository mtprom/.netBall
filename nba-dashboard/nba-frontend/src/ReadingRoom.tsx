import { useEffect, useState, type ReactNode } from "react"
import { sameStory, useSavedStories, writeSaved } from "./lib/saved-stories"

export type Article = {
  id: string
  headline: string
  body: ReactNode
  place: string
  related: string[]
  game: { id: string; result: string } | null
}

export type Issue = {
  date: string
  /** Why there is nothing to read, when the schedule explains it. */
  empty?: string
  /** Final scores, when last night brought no article. */
  finals: { date: string; lines: string[] }
  articles: Article[]
}

const TEXT_SIZES = { Standard: "1em", Large: "1.2em", Larger: "1.4em" }
type TextSize = keyof typeof TEXT_SIZES
const sizes = Object.keys(TEXT_SIZES) as TextSize[]
const TEXT_KEY = "netball:reading-room-text"

function storedSize(): TextSize {
  try { return sizes.find(name => name === localStorage.getItem(TEXT_KEY)) ?? "Standard" } catch { return "Standard" }
}

type RoomProps = { issue: Issue; selected: string | null; select: (id: string | null) => void }

export function ReadingRoom({ issue, selected, select }: RoomProps) {
  const [text, setText] = useState(storedSize)
  const saved = useSavedStories()
  const [failed, setFailed] = useState<string | null>(null)
  const { articles, finals } = issue
  const savedItem = ({ id, headline, place }: Article) => ({ edition: issue.date, id, title: headline, place })
  const isSaved = (story: Article) => saved.some(item => sameStory(item, savedItem(story)))
  const bookmarks = articles.filter(isSaved)

  useEffect(() => {
    if (!selected) return
    const summary = document.getElementById("story-" + selected)?.querySelector("summary")
    summary?.focus()
    summary?.scrollIntoView({ block: "nearest" })
  }, [selected])

  function resize(name: TextSize) {
    setText(name)
    try { localStorage.setItem(TEXT_KEY, name) } catch { /* The size still applies until the page closes. */ }
  }

  function toggle(story: Article) {
    const item = savedItem(story)
    setFailed(writeSaved(isSaved(story) ? saved.filter(entry => !sameStory(entry, item)) : [item, ...saved]) ? null : story.id)
  }

  function related(story: Article) {
    const others = articles.filter(other => other !== story && (story.related.includes(other.id) || (story.game && other.game?.id === story.game.id)))
    const oneGame = story.game && others.every(other => other.game?.id === story.game?.id)
    return others.length > 0 && <nav aria-label="Related stories">
      <strong>{oneGame ? `More from ${story.game?.result}` : "Related stories"}</strong>
      {others.map(other => <button key={other.id} onClick={() => select(other.id)}>{other.headline}</button>)}
    </nav>
  }

  return <section className="room">
    <header>
      <time dateTime={issue.date}>{issue.date}</time>
      <h1 tabIndex={-1} id="issue">Reading Room</h1>
      {issue.empty && <p>{issue.empty}</p>}
      {articles.length > 0
        ? <p>{articles.length} {articles.length === 1 ? "article" : "articles"} · Select a headline to read</p>
        : !issue.empty && <p>No qualifying articles for this issue.</p>}
      {bookmarks.length > 0 && <nav aria-label="Saved articles">
        <strong>Saved in this issue</strong>
        {bookmarks.map(story => <button key={story.id} onClick={() => select(story.id)}>{story.headline}</button>)}
      </nav>}
      {articles.length > 0 && <fieldset>
        <legend>Article text</legend>
        {sizes.map(name => <label key={name}>
          <input type="radio" name="text-size" value={name} checked={text === name} onChange={() => resize(name)} />
          {name}
        </label>)}
      </fieldset>}
    </header>
    <div style={{ fontSize: TEXT_SIZES[text] }}>
      {articles.map(story => <details key={story.id} id={"story-" + story.id} open={selected === story.id}>
        <summary onClick={event => {
          event.preventDefault()
          select(selected === story.id ? null : story.id)
        }}>{story.headline}</summary>
        {story.body}
        {related(story)}
        <button className="secondary" onClick={() => toggle(story)}>{isSaved(story) ? "Remove from saved" : "Save article"}</button>
        {failed === story.id && <p role="alert">Couldn’t update saved articles. Check browser storage.</p>}
        <a href="#issue" onClick={event => {
          event.preventDefault()
          select(null)
          document.getElementById("issue")?.focus()
        }}>Back to {issue.date} issue</a>
      </details>)}
    </div>
    {finals.lines.length > 0 && <div className="limited">
      <h2>Final scores · {finals.date}</h2>
      <ul>{finals.lines.map((line, i) => <li key={i}>{line}</li>)}</ul>
    </div>}
  </section>
}
