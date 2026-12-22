import { CHART } from "@/data/palette"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { formatMetricValue, getMetricValue, metricLabel } from "@/data/player-history"
import type { PlayerHistoryMetricKey, PlayerHistorySplit } from "@/types/player-history"

export default function PlayerSplitChart({ title, data, metric }: { title: string; data: PlayerHistorySplit[]; metric: PlayerHistoryMetricKey }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>{title}</CardTitle>
        <small>{metricLabel(metric)} · {data.map(row => `${row.gamesPlayed} ${row.label.toLowerCase()}`).join(", ")}</small>
      </CardHeader>
      <CardContent>
        <Plot title={`${metricLabel(metric)}, ${title}`} kind="bar" height={220} labelHeading="Split" labels={data.map(row => row.label)} details={data.map(row => `${row.label} · ${row.gamesPlayed} games`)} series={[{ name: metricLabel(metric), color: CHART.rust, values: data.map(row => (row.gamesPlayed ? getMetricValue(row, metric) : null)) }]} format={value => formatMetricValue(metric, value)} />
      </CardContent>
    </Card>
  )
}
