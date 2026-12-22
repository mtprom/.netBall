import { seasonLabel } from "@/lib/season"
import Plot from "@/components/paper/Plot"
import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { CHART } from "@/data/palette"
import { percent, signed } from "@/lib/format"
import type { PlayerHistorySeasonDatum } from "@/types/player-history"

export default function PlayerRoleUsageChart({ seasonStats }: { seasonStats: PlayerHistorySeasonDatum[] }) {
  const labels = seasonStats.map(season => seasonLabel(season.seasonYear))
  return (
    <Card>
      <CardHeader>
        <CardTitle>Role and usage</CardTitle>
        <small>Share of team activity while on the floor</small>
      </CardHeader>
      <CardContent className="space-y-4">
        <Plot
          title="Usage, assist, rebound and impact rates by season"
          kind="line"
          height={230}
          labelHeading="Season"
          labels={labels}
          series={[
            { name: "Usage", color: CHART.rust, values: seasonStats.map(s => s.usgPct) },
            { name: "Assist", color: CHART.ink, dash: true, values: seasonStats.map(s => s.astPct) },
            { name: "Rebound", color: CHART.green, values: seasonStats.map(s => s.rebPct) },
            { name: "PIE", color: CHART.ochre, dash: true, values: seasonStats.map(s => s.pie) },
          ]}
          format={percent}
          axisFormat={value => percent(value, 0)}
        />
        <div>
          <p className="kicker quiet">Net rating</p>
          <Plot title="Net rating by season" kind="bar" height={150} labelHeading="Season" labels={labels} series={[{ name: "Net rating", color: CHART.stone, values: seasonStats.map(s => s.netRating) }]} format={value => signed(value)} axisFormat={value => signed(value, 0)} />
        </div>
      </CardContent>
    </Card>
  )
}
