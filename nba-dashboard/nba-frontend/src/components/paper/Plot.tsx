import { useLayoutEffect, useState, type KeyboardEvent, type PointerEvent } from "react"

export type Series = {
  name: string
  color: string
  values: (number | null)[]
  dash?: boolean
  /** What each value belongs to when series do not share it, such as a game date. */
  captions?: (string | undefined)[]
}

type Props = {
  /** Names the chart for assistive technology, for example "Points by season". */
  title: string
  kind: "line" | "bar"
  labels: string[]
  /** Longer wording for the readout and data table. Falls back to `labels`. */
  details?: string[]
  labelHeading?: string
  series: Series[]
  format?: (value: number) => string
  axisFormat?: (value: number) => string
  domain?: [number, number]
  stacked?: boolean
  shade?: boolean
  reference?: number
  /** Draw every bar but the highest in a lighter tint. */
  spotlight?: boolean
  height?: number
  /** Extra text under a mark, such as "lockout". */
  notes?: (string | undefined)[]
  onSelect?: (index: number) => void
  selectLabel?: string
}

const plain = (value: number) => (Number.isInteger(value) ? value.toLocaleString("en-US") : value.toFixed(1))

function ticksFor(low: number, high: number, whole: boolean) {
  const raw = Math.max(high - low, whole ? 4 : 1e-6) / 4
  const power = 10 ** Math.floor(Math.log10(raw))
  const step = [1, 2, 2.5, 5, 10].map(n => n * power).find(n => n >= raw && (!whole || Number.isInteger(n))) ?? raw
  const first = Math.floor(low / step + 1e-9)
  const last = Math.ceil(high / step - 1e-9)
  return Array.from({ length: Math.max(1, last - first) + 1 }, (_, i) => Number(((first + i) * step).toPrecision(10)))
}

/** The paper's one chart: ruled axes, crisp type at any width, a keyboard readout and a data table. */
export default function Plot({ title, kind, labels, details = labels, labelHeading = "Entry", series, format = plain, axisFormat = format, domain, stacked = false, shade = false, reference, spotlight = false, height = 260, notes, onSelect, selectLabel = "Open" }: Props) {
  const [box, setBox] = useState<HTMLDivElement | null>(null)
  const [width, setWidth] = useState(640)
  const [active, setActive] = useState<number | null>(null)

  useLayoutEffect(() => {
    if (!box) return
    const measure = () => { if (box.clientWidth) setWidth(Math.max(240, Math.floor(box.clientWidth))) }
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(box)
    return () => observer.disconnect()
  }, [box])

  const count = labels.length
  const totals = labels.map((_, i) => series.reduce((sum, s) => sum + (s.values[i] ?? 0), 0))
  const known = (stacked ? totals : series.flatMap(s => s.values)).filter((v): v is number => v !== null)
  if (count === 0 || known.length === 0) return <p className="py-8 text-center muted">No values recorded for this chart.</p>

  let low = domain?.[0] ?? Math.min(...known, ...(kind === "bar" ? [0] : []))
  let high = domain?.[1] ?? Math.max(...known, ...(kind === "bar" ? [0] : []))
  if (!domain && low === high) { low -= kind === "bar" ? 0 : 1; high += 1 }
  const ticks = ticksFor(low, high, known.every(Number.isInteger))
  low = ticks[0]
  high = ticks[ticks.length - 1]

  const gutter = Math.max(...ticks.map(t => axisFormat(t).length)) * 7 + 14
  const top = 24
  const bottom = height - (notes?.some(Boolean) ? 44 : 30)
  const slot = (width - gutter - 6) / count
  const x = (i: number) => gutter + slot * (i + 0.5)
  const y = (v: number) => bottom - ((v - low) / (high - low)) * (bottom - top)
  const group = stacked ? 1 : series.length
  const bar = Math.max(1.5, Math.min(kind === "bar" ? 46 : 0, (slot * (count > 24 ? 0.8 : 0.66)) / group))
  const labelSpace = Math.max(...labels.map(l => l.length)) * 7 + 12
  const every = Math.max(1, Math.ceil(labelSpace / slot))
  const showBarValues = kind === "bar" && !stacked && slot / group >= 34 && count <= 14
  const peak = kind === "line" && series.length === 1 ? series[0].values.indexOf(Math.max(...known)) : -1
  const lastKnown = series.length === 1 ? series[0].values.reduce<number>((at, v, i) => (v === null ? at : i), -1) : -1

  function pick(event: PointerEvent<SVGSVGElement>) {
    const at = event.clientX - event.currentTarget.getBoundingClientRect().left - gutter
    return Math.min(count - 1, Math.max(0, Math.floor(at / slot)))
  }
  function onKeyDown(event: KeyboardEvent) {
    const from = active ?? count - 1
    const next = { ArrowRight: active === null ? 0 : from + 1, ArrowLeft: active === null ? from : from - 1, Home: 0, End: count - 1 }[event.key]
    if (next !== undefined) {
      event.preventDefault()
      setActive(Math.min(count - 1, Math.max(0, next)))
    } else if (event.key === "Escape") {
      setActive(null)
    } else if ((event.key === "Enter" || event.key === " ") && onSelect && active !== null) {
      event.preventDefault()
      onSelect(active)
    }
  }

  const readout = active !== null && active < count ? (
    <>
      <b>{details[active]}</b>
      {series.map(s => <span key={s.name}>{series.length > 1 && <i style={{ background: s.color }} />}<span>{s.name}{s.captions?.[active] && <small>{s.captions[active]}</small>}</span> <b>{s.values[active] === null ? "No data" : format(s.values[active]!)}</b></span>)}
    </>
  ) : null

  return (
    <div className="plot" ref={setBox}>
      {series.length > 1 && (
        <ul className="plot-key">
          {series.map(s => <li key={s.name}><i className={kind === "line" ? (s.dash ? "dash" : "line") : ""} style={{ color: s.color }} />{s.name}</li>)}
        </ul>
      )}
      <div
        className="plot-stage"
        tabIndex={0}
        role={onSelect ? "application" : "group"}
        aria-label={`${title}. ${count} ${count === 1 ? "entry" : "entries"}. Use the arrow keys to read values${onSelect ? " and Enter to open one" : ""}.`}
        onKeyDown={onKeyDown}
        onBlur={() => setActive(null)}
      >
        <svg
          width={width}
          height={height}
          aria-hidden="true"
          style={{ cursor: onSelect ? "pointer" : undefined }}
          onPointerMove={event => { if (event.pointerType === "mouse") setActive(pick(event)) }}
          onPointerLeave={event => { if (event.pointerType === "mouse") setActive(null) }}
          onClick={event => { const at = pick(event as unknown as PointerEvent<SVGSVGElement>); setActive(at); onSelect?.(at) }}
        >
          {active !== null && active < count && <rect x={gutter + slot * active} y={top - 8} width={slot} height={bottom - top + 8} fill="#aa391e14" />}
          {ticks.map(tick => (
            <g key={tick}>
              <path d={`M${gutter} ${y(tick)}H${width}`} stroke="var(--rule)" strokeDasharray={tick === 0 && kind === "bar" ? undefined : "3 3"} />
              <text x={gutter - 9} y={y(tick) + 4} textAnchor="end">{axisFormat(tick)}</text>
            </g>
          ))}
          {reference !== undefined && <path d={`M${gutter} ${y(reference)}H${width}`} stroke="var(--ink)" strokeWidth="1.2" strokeDasharray="7 4" />}

          {kind === "bar" && labels.map((_, i) => {
            let base = 0
            return series.map((s, k) => {
              const value = s.values[i]
              if (value === null) return null
              const from = stacked ? base : 0
              if (stacked) base += value
              const edge = y(from + value)
              const origin = y(Math.max(low, from))
              const left = stacked ? x(i) - bar / 2 : x(i) + (k - series.length / 2) * bar
              return (
                <g key={`${s.name}-${i}`}>
                  <rect x={left} y={Math.min(edge, origin)} width={Math.max(1, bar - (group > 1 ? 1 : 0))} height={Math.max(value === 0 ? 0 : 1, Math.abs(origin - edge))} fill={s.color} opacity={spotlight && value < Math.max(...known) ? 0.68 : 1} />
                  {showBarValues && <text className="value" x={left + bar / 2} y={value < 0 ? edge + 15 : edge - 7} textAnchor="middle">{format(value)}</text>}
                </g>
              )
            })
          })}

          {kind === "line" && series.map(s => {
            const runs: number[][] = [[]]
            s.values.forEach((v, i) => { if (v === null) runs.push([]); else runs[runs.length - 1].push(i) })
            return (
              <g key={s.name}>
                {runs.filter(run => run.length).map(run => {
                  const line = run.map(i => `${x(i)},${y(s.values[i]!)}`).join(" ")
                  return (
                    <g key={run[0]}>
                      {shade && <polygon fill={s.color} opacity="0.11" points={`${x(run[0])},${bottom} ${line} ${x(run[run.length - 1])},${bottom}`} />}
                      <polyline fill="none" stroke={s.color} strokeWidth={count > 60 ? 1.8 : 3} strokeLinejoin="round" strokeDasharray={s.dash ? "7 4" : undefined} points={line} />
                    </g>
                  )
                })}
                {s.values.map((v, i) => v !== null && (count <= 40 || i === active) && (
                  <circle key={i} cx={x(i)} cy={y(v)} r={count > 24 ? 3 : 5} fill={s.dash && count <= 24 ? "var(--paper)" : s.color} stroke={s.dash ? s.color : "var(--paper)"} strokeWidth={count > 24 ? 0 : 2} />
                ))}
              </g>
            )
          })}
          {[...new Set([peak, lastKnown])].map(i => i >= 0 && kind === "line" && (
            <text key={i} className="value" x={Math.min(width - 18, x(i))} y={y(series[0].values[i]!) + (i === lastKnown && i !== peak && (series[0].values[i - 1] ?? -Infinity) > series[0].values[i]! ? 22 : -12)} textAnchor="middle">{format(series[0].values[i]!)}</text>
          ))}

          {labels.map((label, i) => (count - 1 - i) % every === 0 && (
            <text key={i} x={Math.min(x(i), width - (label.length * 6.4) / 2)} y={bottom + 20} textAnchor="middle">{label}</text>
          ))}
          {notes?.map((note, i) => note && <text key={i} x={x(i)} y={bottom + 36} textAnchor="middle" fontStyle="italic">{note}</text>)}
        </svg>
        {readout && (
          <div className="plot-readout" aria-hidden="true" style={x(active!) > width / 2 ? { right: width - x(active!) + slot / 2 + 4 } : { left: x(active!) + slot / 2 + 4 }}>{readout}</div>
        )}
        <p className="sr-only" aria-live="polite">{readout}</p>
      </div>
      <details className="plot-data">
        <summary>Data table</summary>
        <div className="scroll-x" tabIndex={0} role="region" aria-label={`${title}, data table`}>
          <table className="ledger">
            <thead><tr><th scope="col">{labelHeading}</th>{series.map(s => <th scope="col" key={s.name}>{s.name}</th>)}{onSelect && <th scope="col"><span className="sr-only">Action</span></th>}</tr></thead>
            <tbody>{details.map((detail, i) => (
              <tr key={i}>
                <th scope="row">{detail}{notes?.[i] && ` (${notes[i]})`}</th>
                {series.map(s => <td key={s.name}>{s.values[i] === null ? "No data" : format(s.values[i]!)}{s.captions?.[i] && <small className="block">{s.captions[i]}</small>}</td>)}
                {onSelect && <td><button type="button" className="link" onClick={() => onSelect(i)}>{selectLabel}</button></td>}
              </tr>
            ))}</tbody>
          </table>
        </div>
      </details>
    </div>
  )
}
