import { seasonLabel } from "@/lib/season"
import { Card, CardHeader, CardTitle, CardContent } from "@/components/ui/card"
import { SeasonStatDatum } from "@/types/history"

interface SeasonIdentityTagsProps {
  data: SeasonStatDatum[]
  teamColor: string
}

type TagName =
  | "Dominant"
  | "Strong"
  | "Balanced"
  | "Struggling"
  | "Rebuilding"
  | "Blowout Heavy"
  | "Close Games"

function getSeasonTag(d: SeasonStatDatum): TagName {
  const { winPct, closeGames, blowoutGames, gameCount } = d
  if (winPct !== null) {
    if (winPct >= 0.65) return "Dominant"
    if (winPct >= 0.55) return "Strong"
    if (winPct <= 0.35) return "Rebuilding"
    if (winPct <= 0.45) return "Struggling"
  }
  if (gameCount > 0) {
    if (blowoutGames / gameCount >= 0.30) return "Blowout Heavy"
    if (closeGames / gameCount >= 0.35) return "Close Games"
  }
  return "Balanced"
}

// Hex → rgba
function rgba(hex: string, alpha: number): string {
  const r = parseInt(hex.slice(1, 3), 16)
  const g = parseInt(hex.slice(3, 5), 16)
  const b = parseInt(hex.slice(5, 7), 16)
  return `rgba(${r},${g},${b},${alpha})`
}

function tagStyle(tag: TagName, teamColor: string): React.CSSProperties {
  const isHex = teamColor.startsWith("#")
  switch (tag) {
    case "Dominant":
      return {
        backgroundColor: isHex ? rgba(teamColor, 0.95) : teamColor,
        color: "#fff",
        border: "none",
      }
    case "Strong":
      return {
        backgroundColor: isHex ? rgba(teamColor, 0.7) : teamColor,
        color: "#fff",
        border: "none",
      }
    case "Blowout Heavy":
      return {
        backgroundColor: isHex ? rgba(teamColor, 0.3) : teamColor,
        color: "var(--ink)",
        border: "none",
      }
    case "Close Games":
      return {
        backgroundColor: isHex ? rgba(teamColor, 0.16) : teamColor,
        color: "var(--ink)",
        border: "none",
      }
    case "Struggling":
      return {
        backgroundColor: "#f3e3c4",
        color: "#6b4708",
        border: "1px solid #d9bd85",
      }
    case "Rebuilding":
      return {
        backgroundColor: "transparent",
        color: "var(--loss)",
        border: "1px solid var(--loss)",
      }
    case "Balanced":
    default:
      return {
        backgroundColor: "hsl(var(--muted))",
        color: "hsl(var(--muted-foreground))",
        border: "1px solid hsl(var(--border))",
      }
  }
}

export default function SeasonIdentityTags({ data, teamColor }: SeasonIdentityTagsProps) {
  const tagged = data.filter((d) => d.gameCount > 0)

  return (
    <Card>
      <CardHeader className="pb-2">
        <CardTitle>Season Identity</CardTitle>
      </CardHeader>
      <CardContent className="">
        <div
          className="grid gap-x-4 gap-y-6"
          style={{ gridTemplateColumns: "repeat(auto-fit, minmax(112px, 1fr))" }}
        >
          {tagged.map((d) => {
            const tag = getSeasonTag(d)
            const style = tagStyle(tag, teamColor)
            return (
              <div
                key={d.seasonYear}
                className="flex min-h-[56px] flex-col items-center justify-start gap-2 text-center"
              >
                <span className="text-[11px] leading-none text-muted-foreground">
                  {seasonLabel(d.seasonYear)}
                </span>
                <span
                  className="rounded-full px-2 py-0.5 text-[11px] font-semibold whitespace-nowrap"
                  style={style}
                >
                  {tag}
                </span>
              </div>
            )
          })}
        </div>
      </CardContent>
    </Card>
  )
}
