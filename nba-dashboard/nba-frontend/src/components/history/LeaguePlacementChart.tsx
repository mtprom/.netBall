import { seasonLabel } from "@/lib/season"
import TeamMark from "@/components/paper/TeamMark"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { percent } from "@/lib/format"
import { identityIn } from "@/lib/franchise"
import type { LeaguePlacement } from "@/types/history"

/** New Orleans played in the East for these two seasons, but the API ranks every team by its current conference. */
const MOVED = [2002, 2003]

export default function LeaguePlacementChart({ data, teamColor }: { data: LeaguePlacement; teamColor: string }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>League placement</CardTitle>
        <small>No. {data.selectedLeagueRank} in the NBA{!MOVED.includes(data.seasonYear) && <> · No. {data.selectedConferenceRank} in the {data.selectedConference}</>} · {seasonLabel(data.seasonYear)}</small>
      </CardHeader>
      <CardContent>
        <ol className="placement">
          {data.teams.map(team => {
            const selected = team.teamId === data.selectedTeamId, named = identityIn(team.teamId, data.seasonYear)
            return (
              <li key={team.teamId} aria-current={selected || undefined}>
                <small>{team.leagueRank}</small>
                <TeamMark id={team.teamId} size={20} />
                <b><abbr title={named?.fullName ?? team.teamName}>{named?.abbreviation ?? team.abbreviation}</abbr></b>
                <span className="track"><i style={{ width: `${team.winPct * 100}%`, background: selected ? teamColor : "var(--rule)" }} /></span>
                <span>{team.wins}–{team.losses}</span>
                <span className="rate">{percent(team.winPct)}</span>
              </li>
            )
          })}
        </ol>
      </CardContent>
    </Card>
  )
}
