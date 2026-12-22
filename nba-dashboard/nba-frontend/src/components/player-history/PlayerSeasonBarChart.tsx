import { seasonLabel } from "@/lib/season"
import { CHART } from "@/data/palette"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { formatMetricValue, getMetricValue, metricLabel } from "@/data/player-history"
import type { PlayerHistoryMetricKey, PlayerHistorySeasonDatum } from "@/types/player-history"

export default function PlayerSeasonBarChart({ seasonStats, metric }: { seasonStats: PlayerHistorySeasonDatum[]; metric: PlayerHistoryMetricKey }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>By season</CardTitle>
        <small>{metricLabel(metric)}, season average</small>
      </CardHeader>
      <CardContent>
        <Plot title={`${metricLabel(metric)} by season`} kind="bar" labelHeading="Season" labels={seasonStats.map(s => seasonLabel(s.seasonYear))} details={seasonStats.map(s => `${seasonLabel(s.seasonYear)} · ${s.gamesPlayed} games`)} series={[{ name: metricLabel(metric), color: CHART.rust, values: seasonStats.map(s => getMetricValue(s, metric)) }]} format={value => formatMetricValue(metric, value)} />
      </CardContent>
    </Card>
  )
}
