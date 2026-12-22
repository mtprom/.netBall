import { useState } from "react"
import { Segments } from "@/components/paper/controls"
import { abbr } from "@/components/results/results"
import { periodName, periodNote, periodShort, type Periods } from "@/lib/game"
import type { GameDetail } from "@/types/game"

export default function LineScore({ game, periods }: { game: GameDetail; periods: Periods }) {
  const { rows, done } = periods
  const [picked, setPicked] = useState<number | null>(null)
  // Follows a live game to its latest finished period until the reader chooses one.
  const at = picked !== null && picked < done ? picked : done - 1
  const columns = Array.from({ length: Math.max(4, rows[0].length) }, (_, i) => i)
  const note = at >= 0 ? periodNote(game, periods, at) : null
  const sides = [{ id: game.visitorTeamId, total: game.visitorScore }, { id: game.homeTeamId, total: game.homeScore }]

  return (
    <>
      <div className="scroll-x" tabIndex={columns.length > 5 ? 0 : undefined} role={columns.length > 5 ? "region" : undefined} aria-label={columns.length > 5 ? "Line score" : undefined}>
        <table className="ledger line-score">
          <caption className="sr-only">Points by period</caption>
          <thead><tr><th scope="col">Team</th>{columns.map(i => <th scope="col" key={i} aria-label={periodName(i)}>{i < 4 ? i + 1 : periodShort(i)}</th>)}<th scope="col">Total</th></tr></thead>
          <tbody>{sides.map(({ id, total }, side) => (
            <tr key={id}>
              <th scope="row">{abbr(id)}</th>
              {columns.map(i => <td key={i} className={i === at ? "picked" : undefined}>{rows[side][i] ?? "–"}</td>)}
              <td className="strong">{total}</td>
            </tr>
          ))}</tbody>
        </table>
      </div>
      {note ? <>
        <div className="note-head">
          <p className="kicker">{done > 4 ? "Period notes" : "Quarter notes"}</p>
          <Segments label="Period" value={at} onChange={setPicked} options={Array.from({ length: done }, (_, i) => ({ value: i, label: periodShort(i), title: periodName(i) }))} />
        </div>
        <div aria-live="polite"><h3>{note.title}</h3><p className="copy">{note.text}</p></div>
      </> : <p className="copy">The first quarter is under way. Its note comes when it ends.</p>}
    </>
  )
}
