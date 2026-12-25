import { Link, useSearchParams } from "react-router-dom"
import { getPlayerHistory } from "@/api/player-history"
import { SectionHead } from "@/components/paper/controls"
import RecentPlayers from "@/components/paper/RecentPlayers"
import LogNotice from "@/components/player-history/LogNotice"
import { Bones, Message } from "@/components/paper/States"
import PlayerBestWorstPanel from "@/components/player-history/PlayerBestWorstPanel"
import PlayerGameLogPanel from "@/components/player-history/PlayerGameLogPanel"
import PlayerHistoryFilterBar, { PlayerPicker } from "@/components/player-history/PlayerHistoryFilterBar"
import PlayerRecent from "@/components/player-history/PlayerRecent"
import PlayerRoleUsageChart from "@/components/player-history/PlayerRoleUsageChart"
import PlayerSeasonBarChart from "@/components/player-history/PlayerSeasonBarChart"
import PlayerSplitChart from "@/components/player-history/PlayerSplitChart"
import PlayerSummaryCards from "@/components/player-history/PlayerSummaryCards"
import PlayerTrendChart from "@/components/player-history/PlayerTrendChart"
import { PLAYER_HISTORY_METRICS } from "@/data/player-history"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useRememberPlayer } from "@/hooks/useRememberPlayer"
import { useRequest } from "@/hooks/useRequest"
import { parseStat } from "@/lib/appearances"
import { parsePlayer, playerKey, playerPath } from "@/lib/links"
import { FIRST_SEASON, parseSeason, seasonOf } from "@/lib/season"
import type { PlayerHistoryFilter, PlayerHistoryMetricKey, PlayerHistorySearchResult } from "@/types/player-history"

export default function PlayerHistoryPage() {
  const [params, setParams] = useSearchParams()
  const latest = seasonOf()
  const playerId = parsePlayer(params.get("player"))
  const fromSeason = parseSeason(params.get("from"), FIRST_SEASON)
  const toSeason = Math.max(fromSeason, parseSeason(params.get("to"), latest))
  const narrowed = fromSeason !== FIRST_SEASON || toSeason !== latest

  // The profile always covers the latest appearances, whatever range the record below shows.
  const career = useRequest(playerId === null ? null : `player-${playerId}`, () => getPlayerHistory(playerId!, FIRST_SEASON, latest))
  const ranged = useRequest(playerId === null || !narrowed ? null : `player-${playerId}-${fromSeason}-${toSeason}`, () => getPlayerHistory(playerId!, fromSeason, toSeason))
  const record = narrowed ? ranged : career
  const profile = career.data
  const data = record.data
  const seasons = profile?.availableSeasonYears ?? []

  const view = params.get("view")
  const metric = params.get("metric") as PlayerHistoryMetricKey | null
  const stat = parseStat(params.get("stat"))
  const filter: PlayerHistoryFilter = {
    playerId,
    fromSeason,
    toSeason,
    granularity: view === "season" || view === "game" ? view : seasons.length > 1 ? "season" : "game",
    metric: metric && metric in PLAYER_HISTORY_METRICS ? metric : "points",
  }
  useRememberPlayer(profile?.player)
  usePageTitle(profile ? profile.player.playerName : "Players")

  function put(changes: Record<string, string | null>) {
    const query = new URLSearchParams(params)
    for (const [key, value] of Object.entries(changes)) {
      if (value === null) query.delete(key)
      else query.set(key, value)
    }
    setParams(query, { replace: true, preventScrollReset: true })
  }
  function setFilter(next: PlayerHistoryFilter) {
    put({
      from: next.fromSeason === FIRST_SEASON ? null : String(next.fromSeason),
      to: next.toSeason === latest ? null : String(next.toSeason),
      metric: next.metric === "points" ? null : next.metric,
      ...(next.granularity !== filter.granularity && { view: next.granularity }),
    })
  }
  const selectPlayer = (player: PlayerHistorySearchResult) => setParams({ player: playerKey(player.playerId, player.playerName) })

  return (
    <>
      <SectionHead title="Players" level={playerId === null || !profile ? 1 : 2}>
        {!profile && <Link className="secondary" to="/compare">Compare players</Link>}
        <PlayerPicker selectedName={profile?.player.playerName ?? ""} onSelect={selectPlayer} />
      </SectionHead>

      {playerId === null ? (
        <>
          <Message title="Pick a player to begin">Search by name above. Every player with a regular-season box score since 1996–97 is here.</Message>
          <RecentPlayers to={player => playerPath(player.id, player.name)} />
        </>
      ) : career.state === "loading" ? (
        <Bones rows={2} height={330} label="Loading player history" />
      ) : !profile ? (
        <Message title="Player history didn’t load" onRetry={career.retry} busy={career.refreshing}>The player may not be in the database, or the connection dropped.</Message>
      ) : (
        <>
          <LogNotice request={career} />
          <PlayerRecent
            player={profile.player}
            games={profile.gameLog}
            size={params.get("last") === "10" ? 10 : 5}
            stat={stat}
            onSize={size => put({ last: size === 10 ? "10" : null })}
            onStat={next => put({ stat: next === "points" ? null : next })}
          />

          <SectionHead title="The full record" />
          <PlayerHistoryFilterBar filter={filter} availableSeasonYears={seasons} onFilterChange={setFilter} onReset={() => setParams({ player: params.get("player")! }, { preventScrollReset: true })} />

          {narrowed && <LogNotice request={record} />}
          {record.state === "loading" ? <div className="mt-6"><Bones rows={3} height={260} label="Loading the record" /></div>
            : !data ? <Message title="This range didn’t load" onRetry={record.retry} busy={record.refreshing}>Your filters are still set.</Message>
            : data.metrics.totalGames === 0 ? <Message title="No games in this range">{profile.player.playerName} has no regular-season box scores for these seasons.</Message>
            : !data.gameLog.length ? null : (
              <div className="mt-6 grid gap-8">
                <PlayerSummaryCards metrics={data.metrics} />
                <PlayerTrendChart games={data.gameLog} seasonStats={data.seasonStats} metric={filter.metric} granularity={filter.granularity} onMetricChange={next => setFilter({ ...filter, metric: next })} />
                <div className="pairs">
                  <PlayerSeasonBarChart seasonStats={data.seasonStats} metric={filter.metric} />
                  <PlayerRoleUsageChart seasonStats={data.seasonStats} />
                  <PlayerSplitChart title="Home and away" data={data.homeAwaySplits} metric={filter.metric} />
                  <PlayerSplitChart title="Wins and losses" data={data.winLossSplits} metric={filter.metric} />
                </div>
                <PlayerBestWorstPanel highlights={data.highlights} />
                <PlayerGameLogPanel key={`${playerId}-${fromSeason}-${toSeason}`} games={data.gameLog} />
              </div>
            )}
        </>
      )}
    </>
  )
}
