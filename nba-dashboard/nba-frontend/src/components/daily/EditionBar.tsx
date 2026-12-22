import { useEditionDates } from "./useEditions"
import type { Paper } from "../../types/daily"
import { formatDay } from "../../lib/format"
import Icon from "../paper/Icon"

type Props = { date: string; today: string; paper: Paper | null; onChange: (date: string) => void }

const shift = (day: string, by: number) => new Date(Date.parse(`${day}T00:00:00Z`) + by * 864e5).toISOString().slice(0, 10)
const long: Intl.DateTimeFormatOptions = { weekday: "long", month: "long", day: "numeric", year: "numeric" }

/** Edition date, the game date it covers, and controls for moving between editions. */
export default function EditionBar({ date, today, paper, onChange }: Props) {
  const listed = useEditionDates()
  const earlier = listed.filter(day => day < date)
  const later = listed.filter(day => day > date && day <= today)
  // Without a calendar the controls step one day at a time.
  const previous = listed.length ? earlier[earlier.length - 1] : shift(date, -1)
  const next = listed.length ? later[0] : date < today ? shift(date, 1) : undefined

  return (
    <div className="edition-bar">
      <p>
        <b>{date === today ? "Today’s edition" : "Edition"}</b> <time dateTime={date}>{formatDay(date, long)}</time>
        {paper && <small> Games of <time dateTime={paper.gameDate}>{formatDay(paper.gameDate, { month: "long", day: "numeric" })}</time></small>}
        {paper?.reconstructed && <span className="tag">Reconstructed</span>}
        {paper?.status === "limited" && <span className="tag">Limited</span>}
      </p>
      <div role="group" aria-label="Change edition">
        <button type="button" className="round" aria-label="Previous edition" disabled={!previous} onClick={() => previous && onChange(previous)}><Icon name="left" /></button>
        <input type="date" aria-label="Edition date" value={date} min={listed[0]} max={today} onChange={event => { if (event.target.value && event.target.value <= today) onChange(event.target.value) }} />
        <button type="button" className="round" aria-label="Next edition" disabled={!next} onClick={() => next && onChange(next)}><Icon name="right" /></button>
        {date !== today && <button type="button" className="link" onClick={() => onChange(today)}>Today</button>}
      </div>
    </div>
  )
}
