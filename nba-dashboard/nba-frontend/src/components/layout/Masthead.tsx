import { useEffect, useState } from "react"
import { Link, useLocation } from "react-router-dom"
import { SECTIONS, sectionPath } from "../../data/sections"
import { chicagoDate, formatDay } from "../../lib/format"
import { useSavedStories } from "../../lib/saved-stories"
import Icon, { Ball } from "../paper/Icon"
import SavedDialog from "../paper/SavedDialog"
import SearchDialog from "../paper/SearchDialog"

export default function Masthead() {
  const saved = useSavedStories()
  const [open, setOpen] = useState<"search" | "saved" | null>(null)
  const close = () => setOpen(null)
  const today = chicagoDate()

  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      const field = event.target instanceof HTMLElement && event.target.closest("input, select, textarea, [contenteditable]")
      const slash = event.key === "/" && !field && !event.metaKey && !event.ctrlKey && !event.altKey
      const command = event.key.toLowerCase() === "k" && (event.metaKey || event.ctrlKey)
      if ((slash || command) && !document.querySelector("dialog[open]")) {
        event.preventDefault()
        setOpen("search")
      }
    }
    window.addEventListener("keydown", shortcut)
    return () => window.removeEventListener("keydown", shortcut)
  }, [])

  return (
    <header className="wrap">
      <div className="mast">
        <div className="mast-date">
          <Ball />
          <div>
            <b className="kicker !text-[color:var(--ink)]">Daily edition</b>
            <small className="long">{formatDay(today, { weekday: "long", month: "long", day: "numeric", year: "numeric" })}</small>
            <small className="short">{formatDay(today, { month: "short", day: "numeric" })}</small>
          </div>
        </div>
        <Link to="/" className="wordmark" aria-label=".netBall home">.netBall</Link>
        <div className="mast-tools">
          <button type="button" className="saved" aria-label={`Saved stories, ${saved.length}`} onClick={() => setOpen("saved")}>
            <Icon name="save" filled={saved.length > 0} /><span>Saved</span> {saved.length}
          </button>
          <button type="button" className="round" aria-label="Search players and teams" aria-keyshortcuts="/ Meta+K Control+K" onClick={() => setOpen("search")}>
            <Icon name="search" />
          </button>
        </div>
      </div>
      <Navigation />
      {open === "search" && <SearchDialog onClose={close} />}
      {open === "saved" && <SavedDialog onClose={close} />}
    </header>
  )
}

function Navigation() {
  const { pathname } = useLocation()
  const current = sectionPath(pathname)
  return (
    <nav className="nav" aria-label="Sections">
      <ul>
        {SECTIONS.map(({ path, label }) => (
          <li key={path}><Link to={path} aria-current={current === path ? "page" : undefined}>{label}</Link></li>
        ))}
      </ul>
    </nav>
  )
}
