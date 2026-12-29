import { useSearchParams } from "react-router-dom"
import { getHistory, type HistoryResponse } from "@/api/history"
import ArchiveSummary from "@/components/history/ArchiveSummary"
import BestWorstGamesPanel from "@/components/history/BestWorstGamesPanel"
import FilterBar from "@/components/history/FilterBar"
import GameLogPanel from "@/components/history/GameLogPanel"
import GameTypeDistribution from "@/components/history/GameTypeDistribution"
import HomeAwayWinRateSplit from "@/components/history/HomeAwayWinRateSplit"
import HomeAwayWinRateTrend from "@/components/history/HomeAwayWinRateTrend"
import LeaguePlacementChart from "@/components/history/LeaguePlacementChart"
import MonthlyHeatmap from "@/components/history/MonthlyHeatmap"
import ScoringEnvironmentTrend from "@/components/history/ScoringEnvironmentTrend"
import SeasonBarChart from "@/components/history/SeasonBarChart"
import SeasonIdentityTags from "@/components/history/SeasonIdentityTags"
import TeamTrajectoryChart from "@/components/history/TeamTrajectoryChart"
import { PageHead } from "@/components/paper/controls"
import Icon from "@/components/paper/Icon"
import { Bones, Message, Notice } from "@/components/paper/States"
import { abbr, getTeamInk, TEAM_INFO } from "@/data/teams"
import { usePageTitle } from "@/hooks/usePageTitle"
import { useRequest } from "@/hooks/useRequest"
import { erasIn, headingFor } from "@/lib/franchise"
import { parseTeam } from "@/lib/links"
import { FIRST_SEASON, parseSeason, seasonOf } from "@/lib/season"
import type { HistoryFilter } from "@/types/history"

export default function HistoryPage() {
  const [params, setParams] = useSearchParams()
  const latest = seasonOf()
  const teamId = parseTeam(params.get("team"))
  const fromSeason = parseSeason(params.get("from"), FIRST_SEASON)
  const toSeason = Math.max(fromSeason, parseSeason(params.get("to"), latest))
  const filter: HistoryFilter = { teamId, fromSeason, toSeason }
  const key = `history-${teamId ?? "all"}-${fromSeason}-${toSeason}`
  const { data, state, retry, refreshing } = useRequest(key, () => getHistory(teamId, fromSeason, toSeason))
  const heading = teamId === null ? null : headingFor(teamId, fromSeason, toSeason)
  usePageTitle(heading ? `${heading.name} · Teams` : "Teams")

  const update = (query: URLSearchParams) => setParams(query, { replace: true, preventScrollReset: true })
  // A new team or range starts again from its own best month.
  function setFilter(next: HistoryFilter) {
    const query = new URLSearchParams()
    if (next.teamId !== null) query.set("team", abbr(next.teamId))
    if (next.fromSeason !== FIRST_SEASON) query.set("from", String(next.fromSeason))
    if (next.toSeason !== latest) query.set("to", String(next.toSeason))
    update(query)
  }
  function setMonth(month: string | null) {
    const query = new URLSearchParams(params)
    if (month) query.set("month", month)
    else query.delete("month")
    update(query)
  }

  const words = heading?.name.split(" ") ?? []
  const nickname = teamId === null ? 1 : (erasIn(teamId, fromSeason, toSeason).pop() ?? TEAM_INFO[teamId])?.name.split(" ").length ?? 1

  return (
    <>
      <PageHead
        kicker="Teams · Season archive"
        title={heading ? <>{words.slice(0, -nickname).join(" ")} <em>{words.slice(-nickname).join(" ")}</em></> : <>The long <em>view.</em></>}
        note={heading ? heading.note : "Every regular season in the archive. Choose a team for its record month by month."}
      >
        <button type="button" className="link" onClick={() => update(new URLSearchParams())}><Icon name="retry" />Reset filters</button>
      </PageHead>
      <FilterBar filter={filter} onChange={setFilter} />

      {state === "loading" ? <div className="mt-8"><Bones rows={1} height={80} label="Loading the archive" /><div className="mt-8"><Bones rows={8} label="Loading months" /></div></div>
        : !data ? <div className="mt-8"><Message title="The archive didn’t load" onRetry={retry} busy={refreshing}>Your team and seasons are still selected.</Message></div>
        : data.metrics.totalGames === 0 ? (
          <div className="mt-8">
            <Message title="No games for these seasons">
              {teamId !== null && !erasIn(teamId, fromSeason, toSeason).length ? `The ${TEAM_INFO[teamId]?.name ?? "selected"} franchise had no team then. Choose later seasons.` : "The archive has no finished regular-season games in this range. That isn’t a record of zero wins."}
            </Message>
          </div>
        ) : <>
          {(state === "error" || data.metrics.seasonsCovered < toSeason - fromSeason + 1) &&
            <Notice onRetry={retry} busy={refreshing}>
              {state === "error" && "The latest refresh failed. These numbers may be out of date. "}
              Games are available for {data.metrics.seasonsCovered} of {toSeason - fromSeason + 1} selected seasons.
            </Notice>}
          <ArchiveSummary filter={filter} metrics={data.metrics} seasons={data.seasonStats} />
          {teamId === null ? <League data={data} full={fromSeason === FIRST_SEASON && toSeason === latest} />
            : <Team key={key} data={data} filter={{ ...filter, teamId }} month={params.get("month")} onMonth={setMonth} />}
          <GameLogPanel key={`games-${key}`} closest={data.closestGames} blowouts={data.blowoutGames} teamId={teamId} />
        </>}
    </>
  )
}

function League({ data, full }: { data: HistoryResponse; full: boolean }) {
  return (
    <div className="archive-charts">
      {full && <SeasonBarChart data={data.seasonBarData} />}
      <div className="pairs">
        <ScoringEnvironmentTrend data={data.seasonStats} />
        <HomeAwayWinRateTrend data={data.seasonStats} />
      </div>
      <GameTypeDistribution data={data.seasonStats} />
    </div>
  )
}

type TeamProps = { data: HistoryResponse; filter: HistoryFilter & { teamId: number }; month: string | null; onMonth: (month: string | null) => void }

function Team({ data, filter, month, onMonth }: TeamProps) {
  const color = getTeamInk(filter.teamId)
  return (
    <>
      <MonthlyHeatmap filter={filter} cells={data.heatmapData} seasons={data.seasonStats} month={month} onMonth={onMonth} />
      <div className="archive-charts">
        {filter.fromSeason === filter.toSeason && data.leaguePlacement
          ? <LeaguePlacementChart data={data.leaguePlacement} teamColor={color} />
          : <TeamTrajectoryChart data={data.seasonStats} teamColor={color} />}
        <div className="pairs">
          <HomeAwayWinRateSplit data={data.seasonStats} teamColor={color} />
          {data.bestWorstGames && <BestWorstGamesPanel data={data.bestWorstGames} />}
        </div>
        <SeasonIdentityTags data={data.seasonStats} />
      </div>
    </>
  )
}
