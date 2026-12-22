import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { formatMetricValue, getMetricValue, metricLabel } from "@/data/player-history"
import type { PlayerHistoryMetricKey, PlayerHistorySeasonDatum } from "@/types/player-history"

export default function PlayerSeasonBarChart({ seasonStats, metric, accentColor }: { seasonStats: PlayerHistorySeasonDatum[]; metric: PlayerHistoryMetricKey; accentColor: string }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>By season</CardTitle>
        <small>{metricLabel(metric)}, season average</small>
      </CardHeader>
      <CardContent>
        <Plot title={`${metricLabel(metric)} by season`} kind="bar" labelHeading="Season" labels={seasonStats.map(s => s.seasonLabel)} details={seasonStats.map(s => `${s.seasonLabel} · ${s.gamesPlayed} games`)} series={[{ name: metricLabel(metric), color: accentColor, values: seasonStats.map(s => getMetricValue(s, metric)) }]} format={value => formatMetricValue(metric, value)} />
      </CardContent>
    </Card>
  )
}
