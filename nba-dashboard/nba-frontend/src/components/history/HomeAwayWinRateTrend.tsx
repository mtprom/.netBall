import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { CHART } from "@/data/palette"
import { percent } from "@/lib/format"
import type { SeasonStatDatum } from "@/types/history"

export default function HomeAwayWinRateTrend({ data }: {
  data: SeasonStatDatum[]
}) {
  const seasons = data.filter(d => d.leagueHomeWinPct !== null && d.gameCount > 0)
  return (
    <Card>
      <CardHeader>
        <CardTitle>Home-court advantage</CardTitle>
        <small>Share of games won by the home team. The dashed line marks 50%.</small>
      </CardHeader>
      <CardContent>
        <Plot title="Home team win rate by season" kind="line" labelHeading="Season" labels={seasons.map(d => seasonLabel(d.seasonYear))} series={[{ name: "Home win rate", color: CHART.blue, values: seasons.map(d => d.leagueHomeWinPct) }]} format={percent} axisFormat={value => percent(value, 0)} domain={[0.4, 0.7]} reference={0.5} />
      </CardContent>
    </Card>
  )
}
