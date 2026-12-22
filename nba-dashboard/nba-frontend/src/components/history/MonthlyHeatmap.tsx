import { useRef, useState, type KeyboardEvent } from "react"
import { SectionHead } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import { Notice } from "@/components/paper/States"
import { BEST_MINIMUM, bestMonth, monthColumns, monthKey, monthName, monthText, outsideGrid, played, rateOf, shadeOf } from "@/lib/archive"
import { erasIn, identityIn, type Era } from "@/lib/franchise"
import { easternToday } from "@/lib/slate"
import { plural, prose } from "@/lib/format"
import { seasonLabel, seasonYears } from "@/lib/season"
import type { HeatmapCell, HistoryFilter, SeasonStatDatum } from "@/types/history"

type Props = {
  filter: HistoryFilter & { teamId: number }
  cells: HeatmapCell[]
  seasons: SeasonStatDatum[]
  /** The month in the address, such as "2025-01". */
  month: string | null
  onMonth: (month: string | null) => void
}

// Written out so the stylesheet build keeps every class.
const SHADES = ["shade0", "shade1", "shade2", "shade3", "shade4"]
const listOf = (items: string[]) => (items.length < 2 ? items.join("") : `${items.slice(0, -1).join(", ")} and ${items[items.length - 1]}`)
const whole = (rate: number) => Math.round(rate * 100)

export default function MonthlyHeatmap({ filter, cells, seasons, month, onMonth }: Props) {
  const { teamId, fromSeason, toSeason } = filter
  const detail = useRef<HTMLDivElement>(null)
  const [stop, setStop] = useState<string | null>(null)

  const found = new Map(cells.map(cell => [monthKey(cell.seasonYear, cell.month), cell]))
  const months = monthColumns(cells)
  const years = seasonYears(fromSeason, toSeason).reverse()
  const long = years.length > 6
  const recorded = new Set(seasons.filter(season => season.gameCount > 0).map(season => season.seasonYear))
  const best = bestMonth(cells)
  const asked = month ? found.get(month) : undefined
  const selected = played(asked) ? asked : null
  const focus = selected ?? best
  const focusKey = focus && monthKey(focus.seasonYear, focus.month)
  const firstRow = years.find(year => recorded.has(year))
  const tabStop = stop ?? focusKey ?? (firstRow === undefined ? null : monthKey(firstRow, months[0]))
  const outside = outsideGrid(cells, seasons)
  const today = easternToday().slice(0, 7)

  // Seasons under one name share a labelled group, newest first.
  const eras = erasIn(teamId, fromSeason, toSeason).reverse()
  const named = new Set(eras.map(era => era.fullName)).size > 1
  const groups: { era: Era | null; years: number[] }[] = []
  for (const year of years) {
    const era = eras.find(item => year >= item.from && year <= item.to) ?? null
    const last = groups[groups.length - 1]
    if (last && last.era === era) last.years.push(year)
    else groups.push({ era, years: [year] })
  }

  function onKeyDown(event: KeyboardEvent<HTMLTableElement>) {
    const button = (event.target as HTMLElement).closest("button")
    if (!button) return
    const rows = [...event.currentTarget.querySelectorAll("tr")].map(row => [...row.querySelectorAll("button")]).filter(row => row.length)
    const row = rows.findIndex(items => items.includes(button)), column = rows[row].indexOf(button)
    const next = { ArrowLeft: rows[row][column - 1], ArrowRight: rows[row][column + 1], ArrowUp: rows[row - 1]?.[column], ArrowDown: rows[row + 1]?.[column], Home: rows[row][0], End: rows[row][rows[row].length - 1] }[event.key]
    if (!/^(Arrow|Home|End)/.test(event.key)) return
    event.preventDefault()
    next?.focus()
  }

  function cellFor(year: number, column: number) {
    const key = monthKey(year, column), cell = found.get(key), when = monthText(year, column, "long")
    const common = { type: "button" as const, tabIndex: key === tabStop ? 0 : -1, onFocus: () => setStop(key) }
    if (!played(cell)) {
      const why = key > today ? "not played yet" : "no games"
      return <button {...common} className="none" aria-disabled="true" aria-label={`${when}, ${why}`} title={`${when}: ${why}`}>–</button>
    }
    const rate = whole(rateOf(cell))
    return (
      <button
        {...common}
        className={SHADES[shadeOf(rateOf(cell))]}
        data-chosen={key === focusKey || undefined}
        aria-pressed={cell === selected}
        aria-label={`${when}, ${rate}% wins, ${cell.wins}–${cell.losses}${cell === best ? ", best month" : ""}`}
        onClick={() => onMonth(cell === selected ? null : key)}
      >
        {rate}<span className="unit">%</span>
      </button>
    )
  }

  return (
    <section>
      <SectionHead title="Monthly win rate"><small>Select a month for its record</small></SectionHead>
      <div className={long ? "heatgrid long" : "heatgrid"}>
        <div>
          <table role="grid" aria-label="Win rate by season and month. Use the arrow keys to move between months." className={["heat", long && "long", months.length > 8 && "many"].filter(Boolean).join(" ")} onKeyDown={onKeyDown}>
            <thead><tr><th scope="col">Season</th>{months.map(column => <th key={column} scope="col">{monthName(column)}</th>)}</tr></thead>
            {groups.map(group => (
              <tbody key={group.years[0]}>
                {named && group.era && <tr className="era"><th scope="rowgroup" colSpan={months.length + 1}>{group.era.fullName}</th></tr>}
                {group.years.map(year => (
                  <tr key={year}>
                    <th scope="row">{seasonLabel(year)}</th>
                    {recorded.has(year) ? months.map(column => <td key={column}>{cellFor(year, column)}</td>)
                      : <td colSpan={months.length} className="gap-row">{identityIn(teamId, year) ? "No games in the archive" : "No team this season"}</td>}
                  </tr>
                ))}
              </tbody>
            ))}
          </table>
          <p className="scale" aria-hidden="true"><i className="none">–</i> No games <span>Fewer wins</span> {SHADES.map(shade => <i key={shade} className={shade} />)} More wins</p>
        </div>
        <aside>
          <div ref={detail} tabIndex={-1} className="month" aria-live="polite">
            {focus ? <>
              <div>
                <p className="kicker">{selected ? "Selected month" : "Best month"}</p>
                <h2>{monthText(focus.seasonYear, focus.month)}</h2>
              </div>
              <p className="big">{prose(`${focus.wins}–${focus.losses}`)}</p>
              <p className="copy">The {identityIn(teamId, focus.seasonYear)?.name} won {whole(rateOf(focus))}% of their {plural(focus.wins + focus.losses, "game")} that month.</p>
              {selected ? best && <button type="button" className="link" onClick={() => { onMonth(null); setStop(null); detail.current?.focus({ preventScroll: true }) }}><Icon name="retry" />Show best month</button>
                : <p className="rule-note"><small>Highest win rate in a month of {BEST_MINIMUM} or more games.</small></p>}
            </> : <>
              <p className="kicker">Best month</p>
              <p className="copy">No month here has {BEST_MINIMUM} games yet. Select one for its record.</p>
            </>}
          </div>
        </aside>
      </div>
      {outside.games > 0 && (
        <Notice>
          {plural(outside.games, "game")} in {listOf(outside.seasons.map(seasonLabel))} {outside.games === 1 ? "was" : "were"} played outside October to April. {outside.games === 1 ? "It counts" : "They count"} in the record above, but the archive doesn’t send {outside.games === 1 ? "its month" : "those months"} yet.
        </Notice>
      )}
    </section>
  )
}
