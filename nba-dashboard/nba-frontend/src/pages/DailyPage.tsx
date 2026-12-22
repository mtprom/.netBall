import { useEffect, useState } from "react"
import { useSearchParams } from "react-router-dom"
import { usePageTitle } from "../hooks/usePageTitle"
import { readDaily, type Edition } from "../api/daily"

function chicagoDate() {
  return new Intl.DateTimeFormat("sv-SE", { timeZone: "America/Chicago" }).format(new Date())
}

export default function DailyPage() {
  const [params] = useSearchParams()
  usePageTitle("Daily")
  const demo = params.has("demo")
  return <DailyReader key={demo ? "demo" : "live"} demo={demo} />
}

function DailyReader({ demo }: { demo: boolean }) {
  const [paper, setPaper] = useState<Edition | null>(null)
  const [message, setMessage] = useState("Checking the morning edition…")

  useEffect(() => {
    let active = true
    async function load() {
      const date = chicagoDate()
      try {
        const response = await fetch(demo ? "/desk-demo.json" : `/editions/${date}.json`, { cache: "no-store" })
        if (!response.ok) throw Error()
        const data = readDaily(await response.json(), demo, date)
        if (active) setPaper(data)
      } catch {
        if (active) {
          setPaper(null)
          setMessage(demo ? "Sample unavailable." : "No edition available yet. Check the scores or come back later.")
        }
      }
    }
    void load()
    const timer = window.setInterval(load, 60000)
    return () => { active = false; window.clearInterval(timer) }
  }, [demo])

  return <DailyView demo={demo} paper={paper} message={message} />
}

export function DailyView({ demo, paper, message }: { demo: boolean; paper: Edition | null; message: string }) {
  return (
    <article className="mx-auto max-w-3xl py-9">
        <p className="kicker">
          {demo ? "Fictional demo" : "Morning paper"}
          {paper?.reconstructed && " · Reconstructed"}
          {paper && <span className="inline-block"> / {paper.edition}</span>}
        </p>
        {paper?.lead === null ? <>
          <h1 className="my-7">Limited edition</h1>
          <p role="status">{paper.reason}</p>
          <h2 className="mt-8 font-semibold">Final scores · {paper.gameDate}</h2>
          <ul className="mt-3 divide-y divide-[color:var(--rule)] border-y border-[color:var(--rule)] text-xl tabular-nums">
            {paper.results.map((result, index) => <li className="py-3" key={index}>{result}</li>)}
          </ul>
        </> : paper ? <>
          <h1 className="my-7">{paper.lead.headline}</h1>
          {paper.tagline && <p className="copy mb-7 break-words">{paper.tagline}</p>}
          <p className="border-y border-[color:var(--rule)] py-4 text-xl font-semibold tabular-nums">{paper.lead.result}</p>
          <details className="mt-6">
            <summary className="cursor-pointer font-semibold">Behind the headline</summary>
            {paper.lead.points != null && paper.lead.teammates != null && (
              <p className="mt-3">{paper.lead.points} points by the featured player + {paper.lead.teammates} by teammates = {paper.lead.points + paper.lead.teammates} team points.</p>
            )}
            <p className="mt-3 text-sm">{paper.gameDate} · Game {paper.lead.gameId}</p>
          </details>
        </> : <p role="status" className="my-8 copy">{message}</p>}
    </article>
  )
}
