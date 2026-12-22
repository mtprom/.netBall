import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { percent } from "@/lib/format"
import type { SeasonStatDatum } from "@/types/history"

export default function TeamTrajectoryChart({ data, teamColor }: {
  data: SeasonStatDatum[]
  teamColor: string
}) {
  const seasons = data.filter(d => d.winPct !== null && d.gameCount > 0)
  const record = (d: SeasonStatDatum) => { const wins = Math.round(d.gameCount * d.winPct!); return `${seasonLabel(d.seasonYear)} · ${wins}–${d.gameCount - wins}` }
  return (
    <Card>
      <CardHeader>
        <CardTitle>Season by season</CardTitle>
        <small>Win rate. The dashed line marks .500.</small>
      </CardHeader>
      <CardContent>
        <Plot title="Win rate by season" kind="line" labelHeading="Season and record" labels={seasons.map(d => seasonLabel(d.seasonYear))} details={seasons.map(record)} series={[{ name: "Win rate", color: teamColor, values: seasons.map(d => d.winPct) }]} format={percent} axisFormat={value => percent(value, 0)} domain={[0, 1]} reference={0.5} />
      </CardContent>
    </Card>
  )
}
