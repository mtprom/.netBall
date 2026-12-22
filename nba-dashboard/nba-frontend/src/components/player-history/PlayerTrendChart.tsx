import { seasonLabel } from "@/lib/season"
import { Picker } from "@/components/paper/controls"
import { CHART } from "@/data/palette"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { formatMetricValue, formatPlayerHistoryDate, getMetricValue, metricLabel, PLAYER_HISTORY_METRICS } from "@/data/player-history"
import { TEAM_INFO } from "@/data/teams"
import type { PlayerHistoryGame, PlayerHistoryGranularity, PlayerHistoryMetricKey, PlayerHistorySeasonDatum } from "@/types/player-history"

interface PlayerTrendChartProps {
  games: PlayerHistoryGame[]
  seasonStats: PlayerHistorySeasonDatum[]
  metric: PlayerHistoryMetricKey
  granularity: PlayerHistoryGranularity
  onMetricChange: (metric: PlayerHistoryMetricKey) => void
}

const METRICS = (Object.keys(PLAYER_HISTORY_METRICS) as PlayerHistoryMetricKey[]).map(value => ({ value, label: metricLabel(value) }))

export default function PlayerTrendChart({ games, seasonStats, metric, granularity, onMetricChange }: PlayerTrendChartProps) {
  const byGame = granularity === "game"
  const oldest = [...games].sort((a, b) => a.date.localeCompare(b.date))
  const labels = byGame ? oldest.map((_, i) => String(i + 1)) : seasonStats.map(season => seasonLabel(season.seasonYear))
  const details = byGame
    ? oldest.map(game => `${formatPlayerHistoryDate(game.date)} ${game.isHome ? "vs" : "at"} ${TEAM_INFO[game.opponentTeamId]?.abbreviation ?? "opponent"}, ${game.won ? "won" : "lost"}`)
    : labels
  const values = (byGame ? oldest : seasonStats).map(row => getMetricValue(row, metric))

  return (
    <Card>
      <CardHeader className="!flex-row flex-wrap items-center justify-between gap-3">
        <div>
          <CardTitle>{metricLabel(metric)} trend</CardTitle>
          <small>{byGame ? `Every appearance in the range, oldest first` : "Season averages, oldest first"}</small>
        </div>
        <Picker label="Metric" value={metric} options={METRICS} onChange={onMetricChange} />
      </CardHeader>
      <CardContent>
        <Plot title={`${metricLabel(metric)} ${byGame ? "by game" : "by season"}`} kind="line" height={300} labelHeading={byGame ? "Game" : "Season"} labels={labels} details={details} series={[{ name: metricLabel(metric), color: CHART.rust, values }]} format={value => formatMetricValue(metric, value)} shade={values.length <= 40} />
      </CardContent>
    </Card>
  )
}
