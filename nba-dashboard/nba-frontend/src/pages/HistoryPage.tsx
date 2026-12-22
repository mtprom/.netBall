import { PageHead } from "@/components/paper/controls"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useState, useEffect, useMemo } from "react"
import { useSearchParams } from "react-router-dom"
import FilterBar from "@/components/history/FilterBar"
import SummaryCards from "@/components/history/SummaryCards"
import SeasonBarChart from "@/components/history/SeasonBarChart"
import GameLogPanel from "@/components/history/GameLogPanel"
import MonthlyHeatmap from "@/components/history/MonthlyHeatmap"
import TeamTrajectoryChart from "@/components/history/TeamTrajectoryChart"
import LeaguePlacementChart from "@/components/history/LeaguePlacementChart"
import HomeAwayWinRateSplit from "@/components/history/HomeAwayWinRateSplit"
import SeasonIdentityTags from "@/components/history/SeasonIdentityTags"
import BestWorstGamesPanel from "@/components/history/BestWorstGamesPanel"
import ScoringEnvironmentTrend from "@/components/history/ScoringEnvironmentTrend"
import HomeAwayWinRateTrend from "@/components/history/HomeAwayWinRateTrend"
import GameTypeDistribution from "@/components/history/GameTypeDistribution"
import { Skeleton } from "@/components/ui/skeleton"
import { HistoryFilter } from "@/types/history"
import { getHistory, type HistoryResponse } from "@/api/history"
import { getTeamInk, TEAM_INFO } from "@/data/teams"
import { parseTeam } from "@/lib/links"
import { FIRST_SEASON, parseSeason, seasonOf } from "@/lib/season"

export default function HistoryPage() {
  usePageTitle("History")
  const [params, setParams] = useSearchParams()
  const latest = seasonOf()
  const teamId = parseTeam(params.get("team"))
  const fromSeason = parseSeason(params.get("from"), FIRST_SEASON)
  const toSeason = Math.max(fromSeason, parseSeason(params.get("to"), latest))
  const filter: HistoryFilter = { teamId, fromSeason, toSeason }

  function setFilter(next: HistoryFilter) {
    const query = new URLSearchParams()
    if (next.teamId !== null) query.set("team", TEAM_INFO[next.teamId].abbreviation)
    if (next.fromSeason !== FIRST_SEASON) query.set("from", String(next.fromSeason))
    if (next.toSeason !== latest) query.set("to", String(next.toSeason))
    setParams(query, { replace: true, preventScrollReset: true })
  }

  const [data, setData] = useState<HistoryResponse | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    let cancelled = false
    setLoading(true)

    getHistory(filter.teamId, filter.fromSeason, filter.toSeason)
      .then((res) => {
        if (!cancelled) setData(res)
      })
      .catch((err) => {
        console.error("Failed to load history", err)
      })
      .finally(() => {
        if (!cancelled) setLoading(false)
      })

    return () => { cancelled = true }
  }, [filter.teamId, filter.fromSeason, filter.toSeason])

  const heatmapSeasons = useMemo(
    () => Array.from(new Set((data?.heatmapData ?? []).map((c) => c.seasonYear))).sort(),
    [data?.heatmapData]
  )

  const isTeamSelected = filter.teamId !== null
  const isFullRange = fromSeason === FIRST_SEASON && toSeason === latest
  const isSingleSeasonTeamView = isTeamSelected && filter.fromSeason === filter.toSeason
  const teamColor = isTeamSelected
    ? getTeamInk(filter.teamId!)
    : "hsl(var(--primary))"

  return (
    <div>
        <PageHead kicker="Season archive" title="History" note={<>Browse and filter historical game records.</>} />

        {/* Filter bar */}
        <div className="mb-6">
          <FilterBar
            filter={filter}
            onFilterChange={setFilter}
            onReset={() => setParams({}, { replace: true })}
          />
        </div>

        {loading || !data ? (
          <div className="space-y-6">
            <div className="grid grid-cols-2 lg:grid-cols-3 gap-4">
              {Array.from({ length: 3 }).map((_, i) => (
                <Skeleton key={i} className="h-[106px] rounded-lg" />
              ))}
            </div>
            <Skeleton className="h-[300px] rounded-lg" />
            <Skeleton className="h-[300px] rounded-lg" />
            <div className="grid grid-cols-1 xl:grid-cols-[55fr_45fr] gap-6">
              <Skeleton className="h-[440px] rounded-lg" />
              <Skeleton className="h-[440px] rounded-lg" />
            </div>
          </div>
        ) : (
          <div className="space-y-6">
            {/* Summary cards — always shown */}
            <SummaryCards metrics={data.metrics} />

            {/* ALL TEAMS mode */}
            {!isTeamSelected && (
              <>
                {isFullRange && <SeasonBarChart data={data.seasonBarData} />}
                <div className="grid grid-cols-1 xl:grid-cols-2 gap-6">
                  <ScoringEnvironmentTrend data={data.seasonStats} />
                  <HomeAwayWinRateTrend data={data.seasonStats} />
                </div>
                <GameTypeDistribution data={data.seasonStats} />
              </>
            )}

            {/* TEAM mode */}
            {isTeamSelected && (
              <>
                {isSingleSeasonTeamView && data.leaguePlacement ? (
                  <LeaguePlacementChart data={data.leaguePlacement} teamColor={teamColor} />
                ) : (
                  <TeamTrajectoryChart data={data.seasonStats} teamColor={teamColor} />
                )}
                <div className="grid grid-cols-1 xl:grid-cols-2 gap-6">
                  <HomeAwayWinRateSplit data={data.seasonStats} teamColor={teamColor} />
                  {data.bestWorstGames && (
                    <BestWorstGamesPanel data={data.bestWorstGames} teamColor={teamColor} />
                  )}
                </div>
                <SeasonIdentityTags data={data.seasonStats} teamColor={teamColor} />
              </>
            )}

            {/* Game log + heatmap — always shown; heatmap only in team mode */}
            <div className={`grid gap-6 ${isTeamSelected ? "grid-cols-1 xl:grid-cols-[55fr_45fr]" : "grid-cols-1"}`}>
              <GameLogPanel
                closestGames={data.closestGames}
                blowoutGames={data.blowoutGames}
              />
              {isTeamSelected && (
                <MonthlyHeatmap
                  data={data.heatmapData}
                  seasonYears={heatmapSeasons}
                  teamColor={teamColor}
                />
              )}
            </div>
          </div>
        )}
    </div>
  )
}
