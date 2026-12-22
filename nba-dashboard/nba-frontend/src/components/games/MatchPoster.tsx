import { getTeamTone } from "@/data/teams"
import { shortName } from "@/lib/slate"
import type { UpcomingGame } from "@/types"

/** Original split-color artwork for a matchup. It stands where the mockup used unlicensed photography. */
export default function MatchPoster({ entry, caption }: { entry: UpcomingGame; caption?: string }) {
  const away = getTeamTone(entry.visitorTeam.id), home = getTeamTone(entry.homeTeam.id)
  const lines = "M-20 26h1240M600 26v500M70 26v90C110 360 330 480 600 480s490-120 530-364V26"
  const key = "M480 26h240v230H480zM600 182a74 74 0 1 0 .1 0M544 68v20a56 56 0 0 0 112 0V68"
  return (
    <figure className="match-poster" style={{ background: home.ground }}>
      <svg viewBox="0 0 1200 400" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
        <defs>
          <clipPath id="visitor-half"><path d="M-900 -400H680L520 800H-900z" /></clipPath>
          <clipPath id="home-half"><path d="M2100 -400H680L520 800H2100z" /></clipPath>
        </defs>
        {([["visitor-half", away], ["home-half", home]] as const).map(([half, tone]) => (
          <g key={half} clipPath={`url(#${half})`}>
            <path d="M-900-400h3000v1200H-900z" fill={tone.ground} />
            <path d={lines + key} fill="none" stroke={tone.detail} strokeWidth="4" strokeOpacity="0.55" />
          </g>
        ))}
        <path d="M680-400 520 800" stroke="var(--paper)" strokeWidth="7" />
      </svg>
      <p aria-hidden="true"><b style={{ color: away.text }}>{shortName(entry.visitorTeam)}</b><b style={{ color: home.text }}>{shortName(entry.homeTeam)}</b></p>
      {caption && <figcaption style={{ color: away.text, background: away.ground }}>{caption}</figcaption>}
    </figure>
  )
}
