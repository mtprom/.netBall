import type { ReactNode } from "react"
import Icon from "./Icon"

type Option<T extends string | number> = { value: T; label: ReactNode; title?: string; disabled?: boolean }

export function Segments<T extends string | number>({ label, options, value, onChange }: { label: string; options: Option<T>[]; value: T; onChange: (value: T) => void }) {
  return (
    <div className="segments" role="group" aria-label={label}>
      {options.map(option => (
        <button key={option.value} type="button" aria-pressed={option.value === value} aria-label={option.title} disabled={option.disabled} onClick={() => onChange(option.value)}>
          {option.label}
        </button>
      ))}
    </div>
  )
}

export function Picker<T extends string | number>({ label, options, value, onChange, id }: { label: string; options: { value: T; label: string; disabled?: boolean }[]; value: T; onChange: (value: T) => void; id?: string }) {
  return (
    <span className="picker">
      <select id={id} aria-label={label} value={value} onChange={event => onChange(options[event.target.selectedIndex].value)}>
        {options.map(option => <option key={option.value} value={option.value} disabled={option.disabled}>{option.label}</option>)}
      </select>
      <Icon name="down" />
    </span>
  )
}

export function SectionHead({ title, children, level = 2 }: { title: ReactNode; children?: ReactNode; level?: 1 | 2 }) {
  const Heading = level === 1 ? "h1" : "h2"
  return <div className="section-head"><Heading>{title}</Heading>{children}</div>
}

export function PageHead({ kicker, title, note, children }: { kicker: string; title: ReactNode; note?: ReactNode; children?: ReactNode }) {
  return (
    <div className="page-head">
      <div>
        <p className="kicker">{kicker}</p>
        <h1>{title}</h1>
        {note && <p className="copy">{note}</p>}
      </div>
      {children}
    </div>
  )
}

export type Sort<K extends string> = { key: K; down: boolean }

/** A column heading that sorts its table. A new column starts with the largest value first. */
export function SortHead<K extends string>({ name, label, sort, onSort, title }: { name: K; label: string; sort: Sort<K>; onSort: (sort: Sort<K>) => void; title?: string }) {
  const active = sort.key === name
  return (
    <th scope="col" aria-sort={active ? (sort.down ? "descending" : "ascending") : undefined}>
      <button type="button" className="sort" title={title} onClick={() => onSort({ key: name, down: active ? !sort.down : true })}>
        {label}<span aria-hidden="true">{active ? (sort.down ? "↓" : "↑") : ""}</span>
      </button>
    </th>
  )
}
