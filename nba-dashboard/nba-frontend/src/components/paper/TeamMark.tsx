import { getTeamInk, getTeamTone, TEAM_INFO } from "../../data/teams"

/** Original two-tone roundel. League and club logos need licensing, so none are used. */
export default function TeamMark({ id, size = 26, label }: { id: number; size?: number; label?: string }) {
  const { ground, detail, text } = getTeamTone(id)
  return (
    <svg className="mark" width={size} height={size} viewBox="0 0 40 40" aria-hidden="true">
      <circle cx="20" cy="20" r="19" fill={ground} stroke={getTeamInk(id)} strokeWidth="1" />
      {size < 40 ? (
        <path d="M1 20h38M20 1v38M7 6q17 14 0 28M33 6q-17 14 0 28" fill="none" stroke={detail} strokeWidth="2.6" />
      ) : (
        <>
          <path d="M5.5 8.5q14.5 7 29 0M5.5 31.5q14.5 -7 29 0" fill="none" stroke={detail} strokeWidth="1.8" />
          <text x="20" y="24.5" textAnchor="middle" fill={text} style={{ font: "800 13px var(--serif)", letterSpacing: "-0.03em" }}>{label ?? TEAM_INFO[id]?.abbreviation ?? "NBA"}</text>
        </>
      )}
    </svg>
  )
}

export function Club({ id, label, size = 26 }: { id: number; label?: string; size?: number }) {
  return <span className="club"><TeamMark id={id} size={size} />{label ?? TEAM_INFO[id]?.name ?? "Unknown team"}</span>
}
