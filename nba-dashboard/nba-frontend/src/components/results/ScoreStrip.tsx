import { abbr } from "../../data/teams"
import { useState } from "react"
import { Link } from "react-router-dom"
import type { Loaded } from "../../hooks/useRequest"
import { gamePath } from "../../lib/links"
import type { Result, SlateResults } from "../../types/daily"
import { formatDay } from "../../lib/format"
import Dialog from "../paper/Dialog"
import Icon from "../paper/Icon"
import TeamMark, { Club } from "../paper/TeamMark"
import { Bones, Notice } from "../paper/States"
import ResultDialog from "./ResultDialog"
import { finalLabel, overtime } from "./results"

/** Finals for one provider game date: a few in the strip, every one in the dialog. */
export default function ScoreStrip({ slate, title }: { slate: SlateResults; title: string }) {
  const [open, setOpen] = useState<"all" | Result | null>(null)
  const { games } = slate
  const day = formatDay(slate.gameDate, { weekday: "long", month: "long", day: "numeric" })
  if (games.length === 0) return slate.coverage !== "complete" ? null : <div className="scores"><p className="kicker">{title}</p><p className="muted">No games were played on {day}.</p></div>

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
        <button type="button" className="link" onClick={() => setOpen("all")}>{slate.coverage === "complete" ? "All" : "View"} {games.length} <Icon name="right" /></button>
      </section>

      {open === "all" && <FinalsDialog slate={slate} onOpen={setOpen} onClose={() => setOpen(null)} />}
      {open && open !== "all" && <ResultDialog key={open.id} game={open} onClose={() => setOpen(null)} />}
    </>
  )
}

export function FinalsDialog({ slate, onOpen, onClose }: { slate: SlateResults; onOpen: (game: Result) => void; onClose: () => void }) {
  return (
    <Dialog title={slate.coverage === "complete" ? "All finals" : "Available finals"} onClose={onClose}>
      <p className="kicker">{formatDay(slate.gameDate, { weekday: "long", month: "long", day: "numeric" })}</p>
      <CoverageNotice slate={slate} />
      <ul className="rows mt-2">
        {slate.games.map(game => (
          <li key={game.id}>
            <button type="button" className="final" onClick={() => onOpen(game)}>
              <Club id={game.visitorTeamId} />
              <b>{game.visitorScore}–{game.homeScore}{!!game.overtimes && <small> {overtime(game.overtimes)}</small>}</b>
              <Club id={game.homeTeamId} />
            </button>
          </li>
        ))}
      </ul>
    </Dialog>
  )
}

export function ResultsStatus({ request }: { request: Loaded<SlateResults> }) {
  const { data, state, retry, refreshing } = request
  if (state === "loading") return <Bones rows={1} label="Loading final scores" />
  const refresh = { onRetry: retry, busy: refreshing }
  if (state === "error") return <>
    <Notice {...refresh}>{data ? "The latest score check failed. These finals may be out of date." : "Final scores didn’t load."}</Notice>
    {data && <CoverageNotice slate={data} />}
  </>
  if (!data) return null
  if (data.coverage !== "complete") return <CoverageNotice slate={data} {...refresh} />
  const first = data.games.at(0)
  if (!first) return null
  const count = data.games.length
  return (
    <div className="results-ready">
      <p role="status"><strong>The results are in.</strong> {count} {count === 1 ? "game is" : "games are"} ready to review.</p>
      <Link className="link" to={gamePath(first)}>Open Game Center · {abbr(first.visitorTeamId)} at {abbr(first.homeTeamId)} <Icon name="right" /></Link>
    </div>
  )
}

function CoverageNotice({ slate, ...refresh }: { slate: SlateResults; onRetry?: () => void; busy?: boolean }) {
  if (slate.coverage === "complete") return null
  const day = formatDay(slate.gameDate, { month: "long", day: "numeric" })
  if (slate.expected === null || slate.coverage === "unknown") {
    return <Notice {...refresh}>{slate.games.length ? "Some finals may be missing." : "No finals are available."} We can’t confirm the full schedule for {day}.</Notice>
  }
  return <Notice {...refresh}>{slate.games.length} of {slate.expected} finals are in for {day}. The rest are still being checked.</Notice>
}
