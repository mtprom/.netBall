import { useEffect, useRef } from "react"
import "./scoring-art.css"

export type ScoringEvidence = {
  player: string
  team: string
  date: string
  color: string
  // Complete verified appearances in chronological order, including the featured game.
  scores: readonly number[]
}

type Graphic = "points-poster" | "breakout" | "drop" | "run"

/** Whether the scores can support the graphic. Callers use it to choose a fallback. */
export function canDraw(graphic: Graphic, scores: readonly number[]) {
  return scores.length >= 5 + (graphic === "run" ? 3 : 1) && Array.from(scores).every(n => Number.isSafeInteger(n) && n >= 0)
}

// Discovery supplies the angle. Never infer eligibility or a career record here.
export function ScoringArt({ graphic, evidence }: { graphic: Graphic; evidence: ScoringEvidence }) {
  const { player, team, date, color, scores } = evidence
  const strip = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const chart = strip.current
    if (!chart) return
    // A disclosure can be closed at mount. Show the latest games when it opens.
    const observer = new ResizeObserver(() => { chart.scrollLeft = chart.scrollWidth })
    observer.observe(chart)
    return () => observer.disconnect()
  }, [graphic, scores])

  const recent = graphic === "run" ? 3 : 1
  if (!canDraw(graphic, scores)) return null

  const points = scores[scores.length - 1]
  const earlier = scores.slice(0, -recent)
  const total = earlier.reduce((a, b) => a + b, 0)
  const mean = Math.round(total * 10 / earlier.length) / 10
  const maximum = Math.max(1, ...scores)
  return (
    <figure className="scoring-art">
      {graphic === "points-poster" ?
        <div className="points-poster" style={{ backgroundColor: color }}>
          <svg aria-hidden="true" viewBox="0 0 400 200" preserveAspectRatio="xMidYMid slice">
            <g fill="none" stroke="currentColor" strokeWidth="2">
              <path d="M12 0V38a188 150 0 0 0 376 0V0M135 0V92H265V0"/>
              <circle cx="200" cy="92" r="50"/>
              <path d="M0 12H400M180 25H220"/>
            </g>
          </svg>
          <strong>{points}</strong> points
        </div> :
        <>
          <div className="points-strip" tabIndex={0} role="group" aria-label={`${player}, points per game`} ref={strip}>
            {scores.map((score, index) => {
              const featured = index >= earlier.length
              return <div key={index}>
                <b style={{ color: featured ? color : undefined }}>{score}</b>
                <span style={{ height: score / maximum * 95, backgroundColor: featured ? color : "#898477" }}/>
              </div>
            })}
          </div>
          <p>Points per game · Oldest first</p>
          <p>Previous {earlier.length} games · {mean.toFixed(1)} average
            {graphic === "breakout" && <> · High of {Math.max(...earlier)}</>}
          </p>
          <p><strong>{recent === 3 ? "Last three" : "Final game"} · {scores.slice(-recent).join(" / ")} pts</strong></p>
        </>}
      <figcaption>{player} · {team} · {date}</figcaption>
    </figure>
  )
}
