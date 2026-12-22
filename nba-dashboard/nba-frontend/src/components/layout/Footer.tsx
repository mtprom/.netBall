import { useState } from "react"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"

export default function Footer() {
  const [credits, setCredits] = useState(false)
  return (
    <footer className="wrap foot">
      <span className="wordmark">.netBall</span>
      <small>{import.meta.env.VITE_FIXTURES ? "Sample edition. Players and results are fictional." : "Daily basketball, with the numbers behind it."}</small>
      <button type="button" className="link" onClick={() => setCredits(true)}>Sources &amp; credits</button>
      <button type="button" className="link" onClick={() => { window.scrollTo(0, 0); document.querySelector("main")?.focus({ preventScroll: true }) }}>Top <Icon name="up" /></button>
      {credits && (
        <Dialog title="Sources & credits" onClose={() => setCredits(false)}>
          <p className="copy">Schedules, results and box scores come from the .netBall database, which is filled from NBA statistics feeds. Records cover the regular season unless a page says otherwise.</p>
          <p className="copy">Team roundels, posters and portraits are original drawings. .netBall is not affiliated with the NBA or its teams.</p>
          <p><small>Set in Newsreader and DM Sans, used under the SIL Open Font License 1.1.</small></p>
        </Dialog>
      )}
    </footer>
  )
}
