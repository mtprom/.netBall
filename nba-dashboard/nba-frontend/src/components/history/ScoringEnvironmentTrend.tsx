import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { CHART } from "@/data/palette"
import type { SeasonStatDatum } from "@/types/history"

export default function ScoringEnvironmentTrend({ data }: {
  data: SeasonStatDatum[]
}) {
  const seasons = data.filter(d => d.avgTotalPoints !== null && d.gameCount > 0)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Scoring environment</CardTitle>
        <small>Average combined points per game</small>
      </CardHeader>
      <CardContent>
        <Plot title="Combined points per game by season" kind="line" labelHeading="Season" labels={seasons.map(d => seasonLabel(d.seasonYear))} series={[{ name: "Combined points", color: CHART.rust, values: seasons.map(d => d.avgTotalPoints) }]} format={value => value.toFixed(1)} axisFormat={String} shade />
      </CardContent>
    </Card>
  )
}
