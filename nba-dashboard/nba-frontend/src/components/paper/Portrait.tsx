import { getTeamTone } from "../../data/teams"
import { initials } from "../../lib/format"

/** Initials stand in for a headshot until cleared photography exists. */
export default function Portrait({ name, teamId, size = 42 }: { name: string; teamId: number | null; size?: number }) {
  const { ground, detail, text } = getTeamTone(teamId ?? 0)
  return (
    <svg className="mark" width={size} height={size} viewBox="0 0 42 42" aria-hidden="true">
      <path fill={ground} d="M0 0h42v42H0z" />
      <path fill={detail} d="M0 39h42v3H0z" />
      <text x="21" y="26" textAnchor="middle" fill={text} style={{ font: "800 17px var(--serif)", letterSpacing: "-0.04em" }}>{initials(name)}</text>
    </svg>
  )
}
