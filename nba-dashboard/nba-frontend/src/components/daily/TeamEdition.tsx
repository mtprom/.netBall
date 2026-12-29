import { getRecentGames } from "../../api/games"
import { TEAM_INFO, TEAMS } from "../../data/teams"
import { useRequest } from "../../hooks/useRequest"
import { chicagoDate, formatDay } from "../../lib/format"
import { slateDay, whenText } from "../../lib/slate"
import { satOut } from "../../lib/team-edition"
import type { UpcomingGame } from "../../types"
import type { Paper, Result } from "../../types/daily"
import { Picker } from "../paper/controls"
import TeamMark from "../paper/TeamMark"
import { forTeam } from "../results/results"

const REGULAR = 0
const CHOICES = [{ value: REGULAR, label: "Regular paper" }, ...TEAMS.map(team => ({ value: team.id, label: team.fullName }))]

/** Chooses whose story leads the front page. */
export function EditionPicker({ team, onTeam }: { team: number | null; onTeam: (id: number | null) => void }) {
  return (
    <div className="edition-picker">
      {team !== null && <button type="button" className="link" onClick={() => onTeam(null)}>Back to regular paper</button>}
      <span aria-hidden="true">Front page</span>
      <Picker label="Front page" value={team ?? REGULAR} options={CHOICES} onChange={id => onTeam(id === REGULAR ? null : id)} />
    </div>
  )
}

type Props = { team: number; paper: Paper; finals: Result[]; upcoming: UpcomingGame[] }

/** Says why the followed team doesn't lead, above the regular paper. */
export function NoTeamStory({ team, paper, finals, upcoming }: Props) {
  const off = satOut(paper, team, finals)
  const recent = useRequest(off ? `recent-${team}` : null, () => getRecentGames(team))
  const name = TEAM_INFO[team]?.name
  const last = recent.data?.filter(game => game.gameDate < paper.gameDate).sort((a, b) => b.gameDate.localeCompare(a.gameDate))[0]
  const next = off ? upcoming.find(entry => slateDay(entry) === chicagoDate() && [entry.game.homeTeamId, entry.game.visitorTeamId].includes(team)) : undefined
  const played = finals.find(game => game.homeTeamId === team || game.visitorTeamId === team)
  return (
    <section className="team-note" aria-label={`${name} edition`}>
      <TeamMark id={team} size={42} />
      <div>
        <p className="kicker">{name} edition</p>
        <p role="status"><b>{off
          ? `The ${name} didn’t play on ${formatDay(paper.gameDate, { month: "long", day: "numeric" })}.`
          : `This edition has no ${name} story.`}</b> The regular paper follows.</p>
        {off && last && <p>Last game: {scoreFor(last, team)}, {formatDay(last.gameDate, { month: "short", day: "numeric" })}.</p>}
        {played && <p>Final: {scoreFor(played, team)}.</p>}
        {next && <p>Today: {next.game.homeTeamId === team
          ? `${next.game.neutralSite ? "facing" : "home to"} the ${TEAM_INFO[next.game.visitorTeamId]?.name}`
          : `${next.game.neutralSite ? "facing" : "at"} the ${TEAM_INFO[next.game.homeTeamId]?.name}`}, {whenText(next)}.</p>}
      </div>
    </section>
  )
}

function scoreFor(game: Result, team: number) {
  const { won, scored, allowed, home, opponentId } = forTeam(game, team)
  return `${won ? "won" : "lost"} ${Math.max(scored, allowed)}–${Math.min(scored, allowed)} ${home ? "against" : "at"} ${TEAM_INFO[opponentId] ? `the ${TEAM_INFO[opponentId].name}` : "their opponent"}`
}
