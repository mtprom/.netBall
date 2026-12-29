import { useState } from "react"
import { Link } from "react-router-dom"
import { SECTIONS } from "../../data/sections"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"

export default function Footer() {
  const [credits, setCredits] = useState(false)
  return (
    <footer className="wrap foot">
      <nav aria-label="Footer" className="flex w-full flex-wrap gap-x-5">
        {SECTIONS.map(({ path, label }) => <Link className="link py-2" key={path} to={path}>{label}</Link>)}
      </nav>
      <span className="wordmark">.netBall</span>
      <small>{import.meta.env.VITE_FIXTURES ? "Sample edition. Players and results are fictional." : "Daily basketball, with the numbers behind it."}</small>
      <button type="button" className="link" onClick={() => setCredits(true)}>Sources &amp; credits</button>
      <button type="button" className="link" onClick={() => { window.scrollTo(0, 0); document.querySelector("main")?.focus({ preventScroll: true }) }}>Top <Icon name="up" /></button>
      {credits && (
        <Dialog title="Sources & credits" onClose={() => setCredits(false)}>
          <p className="copy">Schedules, results and box scores come from the .netBall database, which is filled from NBA statistics feeds. Records cover the regular season unless a page says otherwise.</p>
          <p className="copy">Team roundels, posters and jerseys are original drawings. Player portraits are made from freely licensed photos on Wikimedia Commons, cut out and printed as newsprint. Each one names its photographer and license beside the picture, and those from ShareAlike photos may be reused under the same license. .netBall is not affiliated with the NBA or its teams.</p>
          <p><small>Set in Newsreader and DM Sans, used under the SIL Open Font License 1.1.</small></p>
        </Dialog>
      )}
    </footer>
  )
}
