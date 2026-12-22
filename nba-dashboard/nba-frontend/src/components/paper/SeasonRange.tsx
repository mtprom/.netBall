import { seasonLabel } from "@/lib/season"
import { Picker } from "./controls"

type Props = { years: number[]; from: number; to: number; onChange: (from: number, to: number) => void }

/** Paired season menus that can never form an inverted range. */
export default function SeasonRange({ years, from, to, onChange }: Props) {
  const first = years[0] ?? from
  const last = years[years.length - 1] ?? to
  const start = Math.min(Math.max(from, first), last)
  const end = Math.max(Math.min(to, last), first)
  const options = (blocked: (year: number) => boolean) =>
    (years.length ? years : [from]).map(year => ({ value: year, label: seasonLabel(year), disabled: blocked(year) }))
  return (
    <>
      <div className="filter">
        <span className="kicker quiet" aria-hidden="true">From</span>
        <Picker label="From season" value={start} options={options(year => year > end)} onChange={year => onChange(year, end)} />
      </div>
      <div className="filter">
        <span className="kicker quiet" aria-hidden="true">To</span>
        <Picker label="To season" value={end} options={options(year => year < start)} onChange={year => onChange(start, year)} />
      </div>
    </>
  )
}
