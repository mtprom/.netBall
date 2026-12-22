import { useState } from "react"
import { Link } from "react-router-dom"
import { SectionHead, Segments } from "@/components/paper/controls"
import { Notice } from "@/components/paper/States"
import { TEAM_INFO } from "@/data/teams"
import { signed } from "@/lib/format"
import { appeared, boxState } from "@/lib/game"
import { playerPath } from "@/lib/links"
import type { BoxLine, GameDetail } from "@/types/game"

const MAIN: { key: keyof BoxLine; label: string; title: string }[] = [
  { key: "points", label: "PTS", title: "Points" },
  { key: "rebounds", label: "REB", title: "Rebounds" },
  { key: "assists", label: "AST", title: "Assists" },
  { key: "steals", label: "STL", title: "Steals" },
  { key: "blocks", label: "BLK", title: "Blocks" },
  { key: "turnovers", label: "TO", title: "Turnovers" },
]
const SHOTS: { made: keyof BoxLine; tried: keyof BoxLine; label: string; title: string }[] = [
  { made: "fieldGoalsMade", tried: "fieldGoalsAttempted", label: "FG", title: "Field goals made and attempted" },
  { made: "threePointersMade", tried: "threePointersAttempted", label: "3P", title: "Three-pointers made and attempted" },
  { made: "freeThrowsMade", tried: "freeThrowsAttempted", label: "FT", title: "Free throws made and attempted" },
]

export default function BoxScore({ game }: { game: GameDetail }) {
  const sides = [
    { id: game.visitorTeamId, players: appeared(game.visitorPlayers), score: game.visitorScore },
    { id: game.homeTeamId, players: appeared(game.homePlayers), score: game.homeScore },
  ]
  const won = (game.homeScore ?? 0) > (game.visitorScore ?? 0) ? 1 : 0
  const [side, setSide] = useState(won)
  const { id, players, score } = sides[side]
  // Rates alone cannot tell no attempts from no makes, so shooting waits for the counts.
  const shots = players.some(player => player.fieldGoalsAttempted !== undefined)
  const short = sides.filter(entry => boxState(entry.players, entry.score) !== "complete")
  const name = TEAM_INFO[id]?.name ?? "Team"

  return (
    <section>
      <SectionHead title="Box score">
        <Segments label="Team" value={side} onChange={setSide} options={sides.map((entry, i) => ({ value: i, label: TEAM_INFO[entry.id]?.name ?? "Team" }))} />
      </SectionHead>
      {short.length > 0 && <Notice>The box score is incomplete. The lines for the {short.map(entry => TEAM_INFO[entry.id]?.name).join(" and the ")} don’t add up to the score yet.</Notice>}
      {players.length === 0 ? <p className="copy muted">No player lines have arrived for the {name}.</p> : (
        <div className="scroll-x" role="region" aria-label={`${name} box score`} tabIndex={0}>
          <table className="ledger form-table box">
            <caption className="sr-only">{name}, {score} points. Most minutes first.</caption>
            <thead><tr>
              <th scope="col">Player</th><th scope="col">MIN</th>
              {MAIN.map(({ key, label, title }) => <th scope="col" key={key}><abbr title={title} className="no-underline">{label}</abbr></th>)}
              {shots && SHOTS.map(({ label, title }) => <th scope="col" key={label}><abbr title={title} className="no-underline">{label}</abbr></th>)}
              <th scope="col"><abbr title="Plus-minus" className="no-underline">+/−</abbr></th>
            </tr></thead>
            <tbody>{players.map(player => {
              const label = <span>{player.playerName}{player.position && <small>{player.position}</small>}</span>
              return (
                <tr key={player.playerId || player.playerName}>
                  <th scope="row">{player.playerId > 0 ? <Link to={playerPath(player.playerId, player.playerName)}>{label}</Link> : label}</th>
                  <td>{Math.round(player.minutes)}</td>
                  {MAIN.map(({ key }) => <td key={key} className={key === "points" ? "strong" : undefined}>{player[key]}</td>)}
                  {shots && SHOTS.map(({ made, tried, label }) => <td key={label}>{player[made] ?? "–"}–{player[tried] ?? "–"}</td>)}
                  <td>{signed(player.plusMinus, 0)}</td>
                </tr>
              )
            })}</tbody>
          </table>
        </div>
      )}
    </section>
  )
}
