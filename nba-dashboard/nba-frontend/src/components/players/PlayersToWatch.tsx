import { useState } from "react"
import { Link } from "react-router-dom"
import Icon from "@/components/paper/Icon"
import Portrait from "@/components/paper/Portrait"
import { Message } from "@/components/paper/States"
import { formatDay, percent, signed } from "@/lib/format"
import { playerPath } from "@/lib/links"
import { seasonOf } from "@/lib/season"
import { shortName } from "@/lib/slate"
import type { MatchupGame, MatchupHistory, OutperformingPlayer, PlayerSeasonAvg } from "@/types"

const SHORT_LIST = 5

type Props = { matchup: MatchupHistory; seasonAverages: Partial<Record<number, PlayerSeasonAvg>> }

/** Players who beat their current season average the last time these teams met. */
function computeOutperformers(game: MatchupGame, seasonAverages: Partial<Record<number, PlayerSeasonAvg>>) {
  const lines = [
    ...game.homePlayerStats.map(line => ({ line, teamId: game.homeTeam.id })),
    ...game.visitorPlayerStats.map(line => ({ line, teamId: game.visitorTeam.id })),
  ]
  const outperformers: OutperformingPlayer[] = []
  let comparable = 0
  for (const { line, teamId } of lines) {
    const season = seasonAverages[line.playerId]
    if (!season || line.minutes <= 0) continue
    comparable++
    const delta = {
      pts: line.points - season.ptsAvg,
      reb: line.rebounds - season.rebAvg,
      ast: line.assists - season.astAvg,
      fgPct: line.fieldGoalPct - season.fgPct,
    }
    if (delta.pts >= 3 || delta.reb >= 2 || delta.ast >= 2 || delta.fgPct >= 0.03) {
      outperformers.push({
        playerId: line.playerId,
        playerName: season.playerName,
        position: season.position,
        jerseyNumber: line.jerseyNumber || season.jerseyNumber,
        teamId,
        vsOpponent: { ptsAvg: line.points, rebAvg: line.rebounds, astAvg: line.assists, fgPct: line.fieldGoalPct, gamesPlayed: 1 },
        seasonAvg: { ptsAvg: season.ptsAvg, rebAvg: season.rebAvg, astAvg: season.astAvg, fgPct: season.fgPct, gamesPlayed: season.gamesPlayed },
        delta,
      })
    }
  }
  return { comparable, outperformers: outperformers.sort((a, b) => b.delta.pts - a.delta.pts) }
}

export default function PlayersToWatch({ matchup, seasonAverages }: Props) {
  const [all, setAll] = useState(false)
  const last = matchup.games.at(0)
  if (!last) return null
  const day = formatDay(last.game.date)
  const thisSeason = last.game.date.slice(0, 10) >= `${seasonOf()}-10-01`
  const { comparable, outperformers } = computeOutperformers(last, seasonAverages)

  if (comparable === 0) return <Message title="Nobody to compare">No current season averages match the players from the {day} meeting.</Message>
  if (outperformers.length === 0) return <Message title="No standouts last time">Nobody clearly beat a season average in the {day} meeting.</Message>

  const teamName = (id: number) => shortName(last.homeTeam.id === id ? last.homeTeam : last.visitorTeam)
  const shown = all ? outperformers : outperformers.slice(0, SHORT_LIST)
  const cell = (value: string | number, change: string) => <td>{value}<small>{change}</small></td>
  return (
    <>
      <p className="copy">Each beat a season average when these teams last met, on {thisSeason ? formatDay(last.game.date, { month: "long", day: "numeric" }) : day}.</p>
      <table className="ledger watch">
        <caption className="sr-only">Each number is from the {day} meeting. The smaller number is the difference from the player’s current season average.</caption>
        <thead><tr><th scope="col">Player</th><th scope="col">PTS</th><th scope="col">REB</th><th scope="col">AST</th><th scope="col">FG%</th></tr></thead>
        <tbody>
          {shown.map(({ playerId, playerName, position, teamId, vsOpponent, delta }) => (
            <tr key={playerId}>
              <th scope="row">
                <Link to={playerPath(playerId, playerName)} className="watch-name"><Portrait name={playerName} teamId={teamId} size={34} /><span>{playerName}<small>{[teamName(teamId), position].filter(Boolean).join(" · ")}</small></span></Link>
              </th>
              {cell(vsOpponent.ptsAvg, signed(delta.pts))}
              {cell(vsOpponent.rebAvg, signed(delta.reb))}
              {cell(vsOpponent.astAvg, signed(delta.ast))}
              {cell(percent(vsOpponent.fgPct, 0), signed(delta.fgPct * 100, 0))}
            </tr>
          ))}
        </tbody>
      </table>
      <p className="flex flex-wrap items-center justify-between gap-x-5">
        <small>Smaller numbers show the difference from the season average.</small>
        {outperformers.length > SHORT_LIST && <button type="button" className="link" aria-expanded={all} onClick={() => setAll(!all)}>{all ? "Show fewer" : `Show all ${outperformers.length}`} <Icon name={all ? "up" : "down"} /></button>}
      </p>
    </>
  )
}
