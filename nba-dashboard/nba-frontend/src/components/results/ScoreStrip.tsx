import { useState } from "react"
import type { Result, SlateResults } from "../../types/daily"
import { formatDay } from "../../lib/format"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"
import TeamMark, { Club } from "../paper/TeamMark"
import { Notice } from "../paper/States"
import ResultDialog from "./ResultDialog"
import { abbr, finalLabel, overtime } from "./results"

/** Finals for one provider game date: a few in the strip, every one in the dialog. */
export default function ScoreStrip({ slate, title }: { slate: SlateResults; title: string }) {
  const [open, setOpen] = useState<"all" | Result | null>(null)
  const { games } = slate
  const missing = slate.coverage === "partial" ? slate.expected - games.length : 0
  const day = formatDay(slate.gameDate, { weekday: "long", month: "long", day: "numeric" })
  if (games.length === 0) return <div className="scores"><p className="kicker">{title}</p><p className="muted">No games were played on {day}.</p></div>

  return (
    <>
      <section className="scores" aria-label={`Final scores, ${day}`}>
        <button type="button" className="scores-title" onClick={() => setOpen("all")}>{title}</button>
        <ul>
          {games.slice(0, 5).map(game => (
            <li key={game.id}>
              <button type="button" onClick={() => setOpen(game)} aria-label={`${abbr(game.visitorTeamId)} ${game.visitorScore}, ${abbr(game.homeTeamId)} ${game.homeScore}, ${finalLabel(game)}. Open result`}>
                {[[game.visitorTeamId, game.visitorScore, game.homeScore], [game.homeTeamId, game.homeScore, game.visitorScore]].map(([id, score, other]) => (
                  <span key={id} className={score > other ? "won" : undefined}><TeamMark id={id} size={20} />{abbr(id)}<b>{score}</b></span>
                ))}
              </button>
            </li>
          ))}
        </ul>
        <button type="button" className="link" onClick={() => setOpen("all")}>All {games.length} <Icon name="right" /></button>
      </section>

      {open === "all" && (
        <Dialog title="All finals" onClose={() => setOpen(null)}>
          <p className="kicker">{day}</p>
          {missing > 0 && <Notice>{games.length} of {slate.expected} finals are in. The rest are still being checked.</Notice>}
          <ul className="rows mt-2">
            {games.map(game => (
              <li key={game.id}>
                <button type="button" className="final" onClick={() => setOpen(game)}>
                  <Club id={game.visitorTeamId} />
                  <b>{game.visitorScore}–{game.homeScore}{game.overtimes > 0 && <small> {overtime(game.overtimes)}</small>}</b>
                  <Club id={game.homeTeamId} />
                </button>
              </li>
            ))}
          </ul>
        </Dialog>
      )}
      {open && open !== "all" && <ResultDialog key={open.id} game={open} onClose={() => setOpen(null)} />}
    </>
  )
}
