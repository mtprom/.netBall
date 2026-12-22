import { getTeamTone } from "../../data/teams"

type Props = {
  teamId: number | null
  value: string
  label: string
  caption?: string
  /** Two parts of one total, drawn as a proportional bar. */
  split?: { label: string; value: number }[] | null
  small?: boolean
}

const PLAIN = { ground: "#201e19", detail: "#aa391e", text: "#faf7ef" }

/** Original artwork for a story: half-court linework in team colors around the number that matters. */
export default function Poster({ teamId, value, label, caption, split, small }: Props) {
  const { ground, detail, text } = teamId === null ? PLAIN : getTeamTone(teamId)
  const total = split?.reduce((sum, part) => sum + part.value, 0) ?? 0
  return (
    <figure className={small ? "poster small" : "poster"} style={{ background: ground, color: text }}>
      <svg viewBox="0 0 600 560" preserveAspectRatio="xMidYMin slice" fill="none" stroke={detail} strokeWidth={small ? 7 : 4} aria-hidden="true">
        <path d="M0 14h600M44 14v118C70 330 180 420 300 420s230-90 256-288V14" />
        <path fill={detail} fillOpacity="0.16" d="M204 14h192v232H204z" />
        <circle cx="300" cy="246" r="74" />
        <path d="M244 62v22a56 56 0 0 0 112 0V62M264 62h72" />
        <circle cx="300" cy="80" r="14" />
      </svg>
      <p className="poster-figure" style={{ ["--digits" as string]: Math.max(2, value.length) }}><b>{value}</b> <span className={small ? "sr-only" : undefined}>{label}</span></p>
      {!small && split && total > 0 && (
        <div className="poster-split" aria-hidden="true">
          {split.map((part, i) => (
            <span key={part.label} style={{ flex: part.value, background: i ? "transparent" : text, color: i ? text : ground, borderColor: text }}>{part.value}</span>
          ))}
        </div>
      )}
      {!small && caption && <figcaption>{caption}</figcaption>}
    </figure>
  )
}
