interface HeatBadgeProps {
  score: number
}

export default function HeatBadge({ score }: HeatBadgeProps) {
  let bg: string
  let text: string

  if (score >= 2.0) {
    bg = "bg-[#692716] text-white"
    text = "ON FIRE"
  } else if (score >= 0.8) {
    bg = "bg-[#e6c9ac] text-[#48291c]"
    text = "Hot"
  } else if (score > -0.8) {
    bg = "bg-muted text-muted-foreground"
    text = "Neutral"
  } else if (score > -2.0) {
    bg = "bg-[#dbe3ea] text-[#2c4a66]"
    text = "Cold"
  } else {
    bg = "bg-[#2c4a66] text-white"
    text = "ICE COLD"
  }

  return (
    <span
      className={`inline-flex items-center gap-1 px-2 py-0.5 text-xs font-semibold ${bg}`}
    >
      {score > 0 ? "+" : ""}
      {score.toFixed(2)} {text}
    </span>
  )
}
