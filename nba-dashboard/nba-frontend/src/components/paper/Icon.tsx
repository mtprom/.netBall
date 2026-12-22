const PATHS = {
  right: "M3 12h17m-7-7 7 7-7 7",
  left: "M21 12H4m7-7-7 7 7 7",
  up: "M12 21V3m-7 7 7-7 7 7",
  down: "m6 9 6 6 6-6",
  search: "M10 3a7 7 0 1 1 0 14 7 7 0 0 1 0-14m5 12 6 6",
  close: "m5 5 14 14M5 19 19 5",
  info: "M12 3a9 9 0 1 1 0 18 9 9 0 0 1 0-18m0 8v5m0-9v.3",
  swap: "M3 8h18l-5-5m5 13H3l5 5",
  paper: "M6 17V4h15v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8h3m4 0h7m-7 4h7m-7 4h4",
  warning: "M12 3 2 21h20ZM12 9v6m0 3v.3",
  check: "m4 13 5 5L20 6",
  retry: "M3 4v6h6M3 10a9 9 0 1 1 1 7",
  save: "M6 4q0-1 1-1h10q1 0 1 1v17l-6-4-6 4Z",
} as const

export type IconName = keyof typeof PATHS

export default function Icon({ name, filled = false }: { name: IconName; filled?: boolean }) {
  return (
    <svg aria-hidden="true" className="icon" viewBox="0 0 24 24" fill={filled ? "currentColor" : "none"} stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d={PATHS[name]} />
    </svg>
  )
}

export function Ball() {
  return (
    <svg className="ball" viewBox="0 0 60 60" fill="none" stroke="currentColor" strokeWidth="2.5" aria-hidden="true">
      <circle cx="30" cy="30" r="27" />
      <path transform="rotate(-28 30 30)" d="M3 30h54M30 3v54M10 11q26 19 0 38M50 11q-26 19 0 38" />
    </svg>
  )
}
