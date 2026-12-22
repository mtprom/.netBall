import { useState, type ReactNode } from "react"
import { Link } from "react-router-dom"
import { SectionHead, SortHead, type Sort } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import TeamMark from "@/components/paper/TeamMark"
import { signed } from "@/lib/format"
import { teamPath } from "@/lib/links"
import { longName } from "@/lib/slate"
import { recordOf } from "@/lib/standings"
import type { StandingsEntry } from "@/types"

type Column = "home" | "road" | "ten" | "off" | "def" | "net" | "pace"
const SHORT_LIST = 10

const share = (text: string) => {
  const record = recordOf(text)
  return record && record.wins + record.losses > 0 ? record.wins / (record.wins + record.losses) : null
}
// The feed sends zeros when a team has no advanced numbers yet.
const rated = (row: StandingsEntry, value: number) => (row.offRating > 0 && row.defRating > 0 ? value : null)
const text = (record: string) => (recordOf(record) ? record.replace("-", "–") : "–")

const COLUMNS: { key: Column; label: string; title: string; value: (row: StandingsEntry) => number | null; show: (row: StandingsEntry) => ReactNode }[] = [
  { key: "home", label: "Home", title: "Home record, sorted by win rate", value: row => share(row.homeRecord), show: row => text(row.homeRecord) },
  { key: "road", label: "Road", title: "Road record, sorted by win rate", value: row => share(row.awayRecord), show: row => text(row.awayRecord) },
  { key: "ten", label: "Last 10", title: "Record in the last 10 games", value: row => share(row.last10), show: row => text(row.last10) },
  { key: "off", label: "Off rtg", title: "Offensive rating", value: row => rated(row, row.offRating), show: row => row.offRating.toFixed(1) },
  { key: "def", label: "Def rtg", title: "Defensive rating", value: row => rated(row, row.defRating), show: row => row.defRating.toFixed(1) },
  { key: "net", label: "Net rtg", title: "Net rating", value: row => rated(row, row.netRating), show: row => <span className={row.netRating > 0 ? "win" : row.netRating < 0 ? "loss" : undefined}>{signed(row.netRating)}</span> },
  { key: "pace", label: "Pace", title: "Possessions per 48 minutes", value: row => (row.pace > 0 ? row.pace : null), show: row => row.pace.toFixed(1) },
]

/** The home, road and advanced numbers behind each record. */
export default function TeamRatings({ rows }: { rows: StandingsEntry[] }) {
  const [sort, setSort] = useState<Sort<Column>>({ key: "net", down: true })
  const [all, setAll] = useState(false)
  const { value } = COLUMNS.find(column => column.key === sort.key)!
  const sorted = [...rows].sort((a, b) => {
    const [x, y] = [value(a), value(b)]
    if (x === null || y === null) return Number(x === null) - Number(y === null)
    return (sort.down ? y - x : x - y) || longName(a.team).localeCompare(longName(b.team))
  })

  return (
    <section>
      <SectionHead title="Behind the records" />
      <div className="scroll-x">
        <table className="ledger form-table ratings">
          <caption className="sr-only">Home, road and advanced team numbers</caption>
          <thead><tr><th scope="col">Team</th>{COLUMNS.map(column => <SortHead key={column.key} name={column.key} label={column.label} title={column.title} sort={sort} onSort={setSort} />)}</tr></thead>
          <tbody>
            {sorted.slice(0, all ? undefined : SHORT_LIST).map(row => (
              <tr key={row.team.id}>
                <th scope="row"><Link to={teamPath(row.team.id)}><TeamMark id={row.team.id} />{longName(row.team)}</Link></th>
                {COLUMNS.map(column => <td key={column.key}>{column.value(row) === null ? "–" : column.show(row)}</td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="flex flex-wrap items-center justify-between gap-x-5">
        <small>Ratings are points per 100 possessions. A lower defensive rating is better.</small>
        {rows.length > SHORT_LIST && <button type="button" className="link" aria-expanded={all} onClick={() => setAll(!all)}>{all ? "Show fewer" : `Show all ${rows.length}`} <Icon name={all ? "up" : "down"} /></button>}
      </p>
    </section>
  )
}
