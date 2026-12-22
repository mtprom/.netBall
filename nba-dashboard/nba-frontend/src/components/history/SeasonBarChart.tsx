import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { CHART } from "@/data/palette"
import type { SeasonBarDatum } from "@/types/history"

export default function SeasonBarChart({ data }: { data: SeasonBarDatum[] }) {
  return (
    <Card>
      <CardHeader><CardTitle>Games per season</CardTitle></CardHeader>
      <CardContent>
        <Plot title="Games per season" kind="bar" labelHeading="Season" labels={data.map(d => seasonLabel(d.seasonYear))} notes={data.map(d => d.annotation ?? undefined)} series={[{ name: "Games", color: CHART.rust, values: data.map(d => d.gameCount) }]} />
      </CardContent>
    </Card>
  )
}
