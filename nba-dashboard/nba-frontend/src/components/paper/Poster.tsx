import type { Portrait } from "../../data/portraits"
import { contrast, getTeamTone, INK, PAPER } from "../../data/teams"

type Props = {
  teamId: number | null
  value: string
  label: string
  caption?: string
  /** Two parts of one total, drawn as a proportional bar. */
  split?: { label: string; value: number }[] | null
  small?: boolean
  /** From usePortrait. Whoever passes a portrait also prints its PhotoCredit, because the license asks for one. */
  portrait?: Portrait | null
  onLost?: () => void
}

const PLAIN = { ground: INK, detail: "#aa391e", text: PAPER }

/** Rough width in ems of a value set in Newsreader ExtraBold, so any value can be sized to its space. */
const widthOf = (value: string) => [...value].reduce((sum, c) => sum + (/[MW]/.test(c) ? 1.12 : /[A-Z]/.test(c) ? 0.88 : /\d/.test(c) ? 0.68 : /[.,]/.test(c) ? 0.28 : 0.52), 0)

/** Points a player scored can be counted out in dots. Records, margins and averages cannot. */
export const pointsIn = (value: string, label: string) => (label === "Points" && /^[1-9]\d?$|^100$/.test(value) ? Number(value) : 0)

/** Artwork for a story: the number that matters beside the player who made it, or beside one dot per point. */
export default function Poster({ teamId, value, label, caption, split, small, portrait, onLost }: Props) {
  const { ground, detail, text } = teamId === null ? PLAIN : getTeamTone(teamId)
  const total = split?.reduce((sum, part) => sum + part.value, 0) ?? 0
  const points = pointsIn(value, label)
  const kind = ["poster", small && "small", (portrait || points > 0) && "beside", contrast(ground, PAPER) < 3 && "pale"].filter(Boolean).join(" ")
  return (
    <figure className={kind} style={{ background: ground, color: text }}>
      {portrait ? <img key={portrait.image} className="poster-face" src={portrait.image} alt={small ? "" : `Portrait of ${portrait.name}`} width={640} height={640} decoding="async" onError={onLost} />
        // Undefined means the portrait is still on its way, so the space stays empty instead of flashing dots.
        : portrait === null && points > 0 && <Dots count={points} color={detail} />}
      <p className="poster-figure" style={{ ["--ems" as string]: widthOf(value).toFixed(2) }}><b>{value}</b> <span className={small ? "sr-only" : undefined}>{label}</span></p>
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

/** Rows of ten, filled from the bottom like a tally. */
function Dots({ count, color }: { count: number; color: string }) {
  const height = Math.ceil(count / 10) * 10
  return (
    <svg className="poster-dots" viewBox={`0 0 100 ${height}`} preserveAspectRatio="xMinYMax meet" fill={color} aria-hidden="true">
      {Array.from({ length: count }, (_, i) => <circle key={i} cx={(i % 10) * 10 + 5} cy={height - Math.floor(i / 10) * 10 - 5} r="3.7" />)}
    </svg>
  )
}
