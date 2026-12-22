import { PageHead } from "@/components/paper/controls"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useEffect, useState } from "react"
import { useSearchParams } from "react-router-dom"
import PlayerBestWorstPanel from "@/components/player-history/PlayerBestWorstPanel"
import PlayerGameLogPanel from "@/components/player-history/PlayerGameLogPanel"
import PlayerHeaderCard from "@/components/player-history/PlayerHeaderCard"
import PlayerHistoryFilterBar from "@/components/player-history/PlayerHistoryFilterBar"
import PlayerRoleUsageChart from "@/components/player-history/PlayerRoleUsageChart"
import PlayerSeasonBarChart from "@/components/player-history/PlayerSeasonBarChart"
import PlayerSplitChart from "@/components/player-history/PlayerSplitChart"
import PlayerSummaryCards from "@/components/player-history/PlayerSummaryCards"
import PlayerTrendChart from "@/components/player-history/PlayerTrendChart"
import { Skeleton } from "@/components/ui/skeleton"
import { getPlayerHistory } from "@/api/player-history"
import { CHART } from "@/data/palette"
import { PLAYER_HISTORY_METRICS } from "@/data/player-history"
import { slug } from "@/lib/format"
import { parsePlayer } from "@/lib/links"
import { FIRST_SEASON, parseSeason, seasonOf } from "@/lib/season"
import { getTeamInk } from "@/data/teams"
import type {
  PlayerHistoryFilter,
  PlayerHistoryMetricKey,
  PlayerHistoryResponse,
  PlayerHistorySearchResult,
} from "@/types/player-history"

export default function PlayerHistoryPage() {
  usePageTitle("Player history")
  const [params, setParams] = useSearchParams()
  const latest = seasonOf()
  const [data, setData] = useState<PlayerHistoryResponse | null>(null)
  const seasons = data?.availableSeasonYears ?? []
  const view = params.get("view")
  const metric = params.get("metric") as PlayerHistoryMetricKey | null
  const fromSeason = parseSeason(params.get("from"), FIRST_SEASON)
  const filter: PlayerHistoryFilter = {
    playerId: parsePlayer(params.get("player")),
    fromSeason,
    toSeason: Math.max(fromSeason, parseSeason(params.get("to"), latest)),
    granularity: view === "season" || view === "game" ? view : seasons.length > 1 ? "season" : "game",
    metric: metric && metric in PLAYER_HISTORY_METRICS ? metric : "points",
  }
  const [loading, setLoading] = useState(false)

  function setFilter(next: PlayerHistoryFilter) {
    const query = new URLSearchParams(params)
    const put = (key: string, value: string, plain: string) => value === plain ? query.delete(key) : query.set(key, value)
    put("from", String(next.fromSeason), String(FIRST_SEASON))
    put("to", String(next.toSeason), String(latest))
    if (next.granularity !== filter.granularity) query.set("view", next.granularity)
    put("metric", next.metric, "points")
    setParams(query, { replace: true, preventScrollReset: true })
  }

  useEffect(() => {
    if (filter.playerId === null) {
      setData(null)
      setLoading(false)
      return
    }

    let cancelled = false
    setLoading(true)

    getPlayerHistory(filter.playerId, filter.fromSeason, filter.toSeason)
      .then((response) => {
        if (!cancelled) setData(response)
      })
      .catch((error) => {
        console.error("Failed to load player history", error)
        if (!cancelled) setData(null)
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })

    return () => {
      cancelled = true
    }
  }, [filter.playerId, filter.fromSeason, filter.toSeason])

  const accentColor = data?.player.currentTeamId != null ? getTeamInk(data.player.currentTeamId) : CHART.rust

  function handleSelectPlayer(player: PlayerHistorySearchResult) {
    setParams({ player: `${slug(player.playerName)}-${player.playerId}` })
  }

  function handleReset() {
    setParams({})
  }

  return (
    <div>
        <PageHead kicker="Box scores" title="Player history" note={<>Browse player box scores and season-level trends across any available range.</>} />

        <div className="mb-6">
          <PlayerHistoryFilterBar
            filter={filter}
            onSelectPlayer={handleSelectPlayer}
            availableSeasonYears={seasons}
            selectedName={data?.player.playerName ?? ""}
            onFilterChange={setFilter}
            onReset={handleReset}
          />
        </div>

        {filter.playerId === null ? (
          <div className="rounded-lg border border-dashed border-border bg-card p-8 text-center">
            <h3 className="text-lg font-medium">Select a player to begin</h3>
            <p className="mt-2 text-sm text-muted-foreground">
              Search for any player already ingested into the database, then adjust the season range or chart view.
            </p>
          </div>
        ) : loading || !data ? (
          <div className="space-y-6">
            <Skeleton className="h-[120px] rounded-lg" />
            <div className="grid grid-cols-2 gap-4 xl:grid-cols-6">
              {Array.from({ length: 6 }).map((_, index) => (
                <Skeleton key={index} className="h-[112px] rounded-lg" />
              ))}
            </div>
            <Skeleton className="h-[340px] rounded-lg" />
            <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
              <Skeleton className="h-[320px] rounded-lg" />
              <Skeleton className="h-[320px] rounded-lg" />
            </div>
            <Skeleton className="h-[540px] rounded-lg" />
          </div>
        ) : data.gameLog.length === 0 ? (
          <div className="rounded-lg border border-border bg-card p-8 text-center">
            <h3 className="text-lg font-medium">No games in this range</h3>
            <p className="mt-2 text-sm text-muted-foreground">
              The selected player has no qualifying regular-season box scores for these seasons.
            </p>
          </div>
        ) : (
          <div className="space-y-6">
            <PlayerHeaderCard player={data.player} accentColor={accentColor} />
            <PlayerSummaryCards metrics={data.metrics} />
            <PlayerTrendChart
              games={data.gameLog}
              seasonStats={data.seasonStats}
              metric={filter.metric}
              granularity={filter.granularity}
              onMetricChange={(metric) => setFilter({ ...filter, metric })}
              accentColor={accentColor}
            />
            <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
              <PlayerSeasonBarChart
                seasonStats={data.seasonStats}
                metric={filter.metric}
                accentColor={accentColor}
              />
              <PlayerRoleUsageChart
                seasonStats={data.seasonStats}
                accentColor={accentColor}
              />
            </div>
            <div className="grid grid-cols-1 gap-6 xl:grid-cols-2">
              <PlayerSplitChart
                title="Home vs Away"
                data={data.homeAwaySplits}
                metric={filter.metric}
                accentColor={accentColor}
              />
              <PlayerSplitChart
                title="Wins vs Losses"
                data={data.winLossSplits}
                metric={filter.metric}
                accentColor={accentColor}
              />
            </div>
            <PlayerBestWorstPanel highlights={data.highlights} accentColor={accentColor} />
            <PlayerGameLogPanel games={data.gameLog} />
          </div>
        )}
    </div>
  )
}
