import { useEffect, useRef, useState } from "react"
import { Link, useLocation } from "react-router-dom"
import { SECTIONS, type Section } from "../../data/sections"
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
  const [more, setMore] = useState(false)
  const nav = useRef<HTMLElement>(null)
  const button = useRef<HTMLButtonElement>(null)
  const extras = SECTIONS.filter(section => section.extra)
  const isCurrent = (section: Section) => section.path === (pathname === "/daily" ? "/" : pathname.startsWith("/games/") ? "/games" : pathname)

  useEffect(() => setMore(false), [pathname])
  useEffect(() => {
    if (!more) return
    const outside = (event: PointerEvent) => { if (!nav.current?.contains(event.target as Node)) setMore(false) }
    document.addEventListener("pointerdown", outside)
    return () => document.removeEventListener("pointerdown", outside)
  }, [more])

  const place = ({ extra }: Section) => (extra === "narrow" ? "narrow" : extra ? "extra" : undefined)
  const current = extras.find(isCurrent)
  const link = (section: Section) => (
    <Link to={section.path} aria-current={isCurrent(section) ? "page" : undefined}>
      <span className="full-label">{section.label}</span><span className="brief-label">{section.brief}</span>
    </Link>
  )

  return (
    <nav
      ref={nav}
      className="nav"
      aria-label="Sections"
      onKeyDown={event => { if (event.key === "Escape" && more) { setMore(false); button.current?.focus() } }}
    >
      <ul>
        {SECTIONS.map(section => <li key={section.path} className={place(section)}>{link(section)}</li>)}
        {extras.length > 0 && (
          <li>
            <button ref={button} type="button" className={current ? `nav-more current ${place(current)}` : "nav-more"} aria-expanded={more} aria-controls="more-sections" onClick={() => setMore(!more)}>
              More <Icon name="down" />
            </button>
          </li>
        )}
      </ul>
      {extras.length > 0 && (
        <div className="nav-sheet" id="more-sections" data-open={more}>
          <ul>{extras.map(section => <li key={section.path} className={place(section)}>{link(section)}</li>)}</ul>
        </div>
      )}
    </nav>
  )
}
