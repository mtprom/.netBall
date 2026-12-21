import { useEffect, useState } from "react"
import { createRoot } from "react-dom/client"
import "./trainer.css"

// Vite serves trainer.html locally. Only index.html is a production build entry.
type ScoringSummary = {
  playerName: string | null
  points: number
  pregameAverage: number
  priorAppearances: number
}

function summary(playerName: string | null, points: number, pregameAverage: number,
  priorAppearances: number): ScoringSummary {
  return { playerName, points, pregameAverage, priorAppearances }
}

function session() {
  return [
    [summary("Sam Rivers", 39, 6, 7), summary("Alex Lake", 50, 28, 12)],
    [summary(null, 0, 24, 18), summary(null, 45, 19, 10)],
    [summary("Kai West", 32, 8, 15), summary("Eli North", 55, 31, 20)],
    [summary(null, 41, 17, 9), summary(null, 12, 33, 11)],
    [summary("Lee Hill", 48, 25, 16), summary("Jay Reed", 28, 5, 8)],
  ].map(([a, b]) => Math.random() < 0.5 ? [a, b] : [b, a])
}

const controls = [
  ["Left", "←", "ArrowLeft"], ["Right", "→", "ArrowRight"],
  ["Both", "B", "b"], ["Neither", "N", "n"], ["Skip", "S", "s"],
] as const
type Choice = typeof controls[number][0]
// PreferenceReason and DiscoveryFlags from History/ScoringDecision.cs
const reasons = [
  [1, "Surprise"], [2, "Historical importance"], [3, "Narrative quality"],
  [4, "Statistical strength"], [5, "Player interest"], [6, "Representation of the night"],
] as const
const flags = [
  [1, "Artificial qualifiers"], [2, "Misleading comparison"],
  [4, "Insufficient context"], [8, "Other"],
] as const
type Decision = {
  pair: ScoringSummary[]
  choice: Choice
  reason: number | null
  leftFlags: number
  rightFlags: number
}

function Feedback({ decision, number, save }: {
  decision: Decision, number: number, save: (updated: Decision) => void
}) {
  const { pair, choice, reason, leftFlags, rightFlags } = decision
  return <details>
    <summary>Pair {number} · {choice} · {reason || leftFlags || rightFlags ? "Feedback saved" : "Optional feedback"}</summary>
    <form onSubmit={event => {
      event.preventDefault()
      const data = new FormData(event.currentTarget)
      const added = (side: string) => data.getAll(side).reduce<number>((bits, value) => bits | Number(value), 0)
      save({
        ...decision,
        reason: Number(data.get("reason")) || reason,
        leftFlags: leftFlags | added("Left"),
        rightFlags: rightFlags | added("Right"),
      })
      const details = event.currentTarget.closest("details")!
      details.open = false
      details.querySelector("summary")?.focus()
    }}>
      <label>Reason for this choice
        <select name="reason" defaultValue={reason ?? ""}>
          {reason === null && <option value="">No reason</option>}
          {reasons.map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </select>
      </label>
      <p>Flag any discovery problems. Saved flags can’t be removed.</p>
      {(["Left", "Right"] as const).map((side, index) => {
        const saved = index === 0 ? leftFlags : rightFlags
        return <fieldset key={side}>
          <legend>{side} · {pair[index].points} pts</legend>
          {flags.map(([bit, label]) => <label key={bit}>
            <input type="checkbox" name={side} value={bit}
              defaultChecked={!!(saved & bit)} disabled={!!(saved & bit)} />
            {label}
          </label>)}
        </fieldset>
      })}
      <button>Save feedback</button>
    </form>
  </details>
}

function Story({ story, side }: { story: ScoringSummary, side: string }) {
  return <article>
    <small>{side}</small>
    <h2>{story.playerName ?? (side === "Left" ? "Player A" : "Player B")}</h2>
    <strong>{story.points}</strong> pts
    <p><b>{story.pregameAverage.toFixed(1)}</b> PPG<br />in {story.priorAppearances} prior games</p>
  </article>
}

function Trainer() {
  const [pairs, setPairs] = useState(session)
  const [decisions, setDecisions] = useState<Decision[]>([])
  const pair = pairs[decisions.length]

  function choose(choice: Choice) {
    setDecisions([...decisions, { pair, choice, reason: null, leftFlags: 0, rightFlags: 0 }])
  }

  useEffect(() => {
    if (!pair) return
    function onKey(event: KeyboardEvent) {
      if (event.target instanceof Element && event.target.closest("form")) return
      if (event.altKey || event.metaKey || event.ctrlKey || event.isComposing) return
      const key = event.key.length === 1 ? event.key.toLowerCase() : event.key
      const control = controls.find(([, , shortcut]) => shortcut === key)
      if (!control) return
      event.preventDefault()
      if (!event.repeat) choose(control[0])
    }
    window.addEventListener("keydown", onKey)
    return () => window.removeEventListener("keydown", onKey)
  }, [pair, decisions])

  return <main>
    <header>Daily <small>Lead trainer · Synthetic</small></header>
    <section aria-live="polite" aria-atomic="true">
      {pair ? <>
        <small>Pair {decisions.length + 1} of {pairs.length} · {pair[0].playerName ? "Identified" : "Anonymous"}</small>
        <h1>Which of these two stories should lead the paper?</h1>
        <div className="stories">
          <Story story={pair[0]} side="Left" />
          <Story story={pair[1]} side="Right" />
        </div>
      </> : <>
        <h1>Session complete</h1>
        <ol>{decisions.map(({ choice }, index) => <li key={index}>Pair {index + 1} · {choice}</li>)}</ol>
      </>}
    </section>
    {pair ? <div className="choices">
      {controls.map(([choice, label, key]) =>
        <button key={choice} aria-keyshortcuts={key} onClick={() => choose(choice)}>
          {choice} <kbd>{label}</kbd>
        </button>)}
    </div> : <button onClick={() => { setPairs(session()); setDecisions([]) }}>Start over</button>}
    {decisions.length > 0 && <Feedback key={decisions.length} number={decisions.length}
      decision={decisions[decisions.length - 1]}
      save={updated => setDecisions([...decisions.slice(0, -1), updated])} />}
    <footer>Practice only. Reloading clears choices and feedback.</footer>
  </main>
}

if (import.meta.env.DEV && import.meta.env.MODE === "trainer")
  createRoot(document.getElementById("root")!).render(<Trainer />)
