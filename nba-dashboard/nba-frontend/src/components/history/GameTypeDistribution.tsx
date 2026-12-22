import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { CHART } from "@/data/palette"
import type { SeasonStatDatum } from "@/types/history"

export default function GameTypeDistribution({ data }: {
  data: SeasonStatDatum[]
}) {
  const seasons = data.filter(d => d.gameCount > 0)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Margins of victory</CardTitle>
        <small>Games per season by final margin</small>
      </CardHeader>
      <CardContent>
        <Plot
          title="Games by margin of victory and season"
          kind="bar"
          stacked
          height={300}
          labelHeading="Season"
          labels={seasons.map(d => seasonLabel(d.seasonYear))}
          series={[
            { name: "Close (5 or fewer)", color: CHART.ink, values: seasons.map(d => d.closeGames) },
            { name: "Moderate (6 to 19)", color: CHART.rule, values: seasons.map(d => d.moderateGames) },
            { name: "Blowout (20 or more)", color: CHART.rust, values: seasons.map(d => d.blowoutGames) },
          ]}
        />
      </CardContent>
    </Card>
  )
}
