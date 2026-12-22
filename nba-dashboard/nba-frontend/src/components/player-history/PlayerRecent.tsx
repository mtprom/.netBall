import { Link } from "react-router-dom"
import { Segments } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import Plot from "@/components/paper/Plot"
import Poster from "@/components/paper/Poster"
import TeamMark from "@/components/paper/TeamMark"
import { CHART } from "@/data/palette"
import { latestAppearances, opponentOf as opponent, RECENT_STATS, type RecentStat } from "@/lib/appearances"
import { formatDay, initials, plural } from "@/lib/format"
import { comparePath } from "@/lib/links"
import type { PlayerHistoryGame, PlayerHistoryPlayer } from "@/types/player-history"

type Props = {
  player: PlayerHistoryPlayer
  /** Every appearance, in any order. Rows without minutes are ignored. */
  games: PlayerHistoryGame[]
  size: number
  stat: RecentStat
  onSize: (size: number) => void
  onStat: (stat: RecentStat) => void
}

export default function PlayerRecent({ player, games, size, stat, onSize, onStat }: Props) {
  const latest = latestAppearances(games, size)
  const oldest = [...latest].reverse()
  const [first, ...rest] = player.playerName.split(" ")
  const teamId = player.currentTeamId
  const chosen = RECENT_STATS.find(entry => entry.value === stat)!

  return (
    <>
      <section className="feature">
        <div className="feature-copy">
          <p className="kicker">{[player.currentTeamName || "No current team", player.position, player.jerseyNumber && `#${player.jerseyNumber}`].filter(Boolean).join(" / ")}</p>
          <h1 className="upright">{first} {rest.length > 0 && <em>{rest.join(" ")}</em>}</h1>
          {latest.length > 0 && <>
            <dl className="stats">
              {RECENT_STATS.map(entry => <div key={entry.value}><dt><abbr title={`${entry.title} per game`} className="no-underline">{entry.label}</abbr></dt><dd>{(latest.reduce((sum, game) => sum + game[entry.value], 0) / latest.length).toFixed(1)}</dd></div>)}
            </dl>
            <div className="bar">
              <small>Per game, {latest.length < size ? `${plural(latest.length, "appearance")} on record` : `last ${size} appearances`}</small>
              <Segments label="Games shown" value={size} onChange={onSize} options={[{ value: 5, label: "Last 5" }, { value: 10, label: "Last 10" }]} />
            </div>
          </>}
          <Link className="secondary" to={comparePath({ id: player.playerId, name: player.playerName })}>Compare <Icon name="right" /></Link>
        </div>
        <Poster teamId={teamId} value={player.jerseyNumber || initials(player.playerName)} label={player.isActive ? player.position : "Inactive"} caption={player.currentTeamName || undefined} />
      </section>

      {latest.length > 0 && (
        <section className="split analysis" aria-label="Recent appearances">
          <div>
            <div className="bar">
              <h2 className="!text-[25px]">{chosen.title} per game</h2>
              <Segments label="Statistic" value={stat} onChange={onStat} options={RECENT_STATS.map(({ value, label, title }) => ({ value, label, title }))} />
            </div>
            <Plot
              title={`${chosen.title}, last ${latest.length} appearances`}
              kind="bar"
              spotlight
              height={280}
              labelHeading="Game"
              labels={oldest.map(opponent)}
              details={oldest.map(game => `${formatDay(game.date, { month: "short", day: "numeric" })} ${opponent(game)}`)}
              series={[{ name: chosen.title, color: CHART.rust, values: oldest.map(game => game[stat]) }]}
            />
          </div>
          <div>
            <div className="bar"><h2 className="!text-[25px]">Recent games</h2><small>Latest first</small></div>
            <table className="ledger">
              <thead><tr><th scope="col">Opponent</th>{RECENT_STATS.map(entry => <th scope="col" key={entry.value}><abbr title={entry.title} className="no-underline">{entry.label}</abbr></th>)}</tr></thead>
              <tbody>{latest.map(game => (
                <tr key={game.gameId}>
                  <th scope="row"><span className="club"><TeamMark id={game.opponentTeamId} size={22} />{opponent(game)} <small className="date">{formatDay(game.date, { month: "short", day: "numeric" })}</small></span></th>
                  {RECENT_STATS.map(entry => <td key={entry.value} className={entry.value === stat ? "strong" : undefined}>{game[entry.value]}</td>)}
                </tr>
              ))}</tbody>
            </table>
            <p className="flex flex-wrap gap-x-5"><a className="link" href="#game-log">Full game log</a><Link className="link" to="/hot">Scoring trends</Link></p>
          </div>
        </section>
      )}
    </>
  )
}
