import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { CHART } from "@/data/palette"
import { percent } from "@/lib/format"
import type { SeasonStatDatum } from "@/types/history"

export default function HomeAwayWinRateSplit({ data, teamColor }: {
  data: SeasonStatDatum[]
  teamColor: string
}) {
  const seasons = data.filter(d => d.homeWinPct !== null && d.awayWinPct !== null)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Where the wins came</CardTitle>
        <small>Share of each season’s wins, home and road</small>
      </CardHeader>
      <CardContent>
        <Plot
          title="Share of wins at home and on the road by season"
          kind="bar"
          stacked
          labelHeading="Season"
          labels={seasons.map(d => seasonLabel(d.seasonYear))}
          series={[
            { name: "Home", color: teamColor, values: seasons.map(d => d.homeWinPct) },
            { name: "Road", color: CHART.rule, values: seasons.map(d => d.awayWinPct) },
          ]}
          format={percent}
          axisFormat={value => percent(value, 0)}
          domain={[0, 1]}
        />
      </CardContent>
    </Card>
  )
}
