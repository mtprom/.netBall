import { Card, CardContent, CardHeader, CardTitle } from "@/components/ui/card"
import { seasonLabel } from "@/lib/season"
import type { SeasonStatDatum } from "@/types/history"

function tagOf({ winPct, closeGames, blowoutGames, gameCount }: SeasonStatDatum): string {
  if (winPct !== null) {
    if (winPct >= 0.65) return "Dominant"
    if (winPct >= 0.55) return "Strong"
    if (winPct <= 0.35) return "Rebuilding"
    if (winPct <= 0.45) return "Struggling"
  }
  if (blowoutGames / gameCount >= 0.3) return "Blowout heavy"
  if (closeGames / gameCount >= 0.35) return "Close games"
  return "Balanced"
}
const TONE: Record<string, string> = { Dominant: "win", Strong: "win", Rebuilding: "loss", Struggling: "loss" }

export default function SeasonIdentityTags({ data }: { data: SeasonStatDatum[] }) {
  return (
    <Card>
      <CardHeader>
        <CardTitle>Season identity</CardTitle>
        <small>Dominant from 65% wins, strong from 55%, struggling at 45% or lower, rebuilding at 35% or lower. Seasons between are named for their blowouts (30% of games) or close games (35%).</small>
      </CardHeader>
      <CardContent>
        <ul className="identity">
          {data.filter(season => season.gameCount > 0).map(season => {
            const tag = tagOf(season)
            return <li key={season.seasonYear}><small>{seasonLabel(season.seasonYear)}</small><b className={TONE[tag]}>{tag}</b></li>
          })}
        </ul>
      </CardContent>
    </Card>
  )
}
