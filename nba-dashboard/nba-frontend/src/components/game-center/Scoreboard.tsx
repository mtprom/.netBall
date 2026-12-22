import type { ReactNode } from "react"
import { Link } from "react-router-dom"
import TeamMark from "@/components/paper/TeamMark"
import { TEAM_INFO } from "@/data/teams"
import { teamPath } from "@/lib/links"

type Side = { id: number; score: number | null; lost: boolean }

export default function Scoreboard({ visitor, home, children }: { visitor: Side; home: Side; children: ReactNode }) {
  const squad = ({ id, score, lost }: Side) => (
    <div className="squad">
      <TeamMark id={id} size={82} />
      <div>
        <p className="kicker">{TEAM_INFO[id]?.city ?? "NBA"}</p>
        <h2><Link to={teamPath(id)}>{TEAM_INFO[id]?.name ?? "Team"}</Link></h2>
      </div>
      <b className={score === null ? "unplayed" : lost ? "muted" : undefined}>{score ?? <><span aria-hidden="true">–</span><span className="sr-only">No score yet</span></>}</b>
    </div>
  )
  return (
    <section className="scoreboard" aria-label="Score">
      {squad(visitor)}
      <div className="status" aria-live="polite">{children}</div>
      {squad(home)}
    </section>
  )
}
