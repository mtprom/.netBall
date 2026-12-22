import { type ReactNode, useEffect, useState } from "react"
import { Link, useSearchParams } from "react-router-dom"
import { readDaily, type Edition } from "../api/daily"

function chicagoDate() {
  return new Intl.DateTimeFormat("sv-SE", { timeZone: "America/Chicago" }).format(new Date())
}

export default function DailyPage() {
  const [params] = useSearchParams()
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

// Offline reader fixtures only. The v1 wire format requires verified scores.
type ScheduleFixture = {
  edition: string
  gameDate: string
  reconstructed: true
  lead: null
  schedule: "confirmedEmpty" | "unconfirmed"
}

type DailyViewProps = { message: string; standalone?: boolean; navigation?: ReactNode; leadAction?: ReactNode } & (
  | { demo: boolean; paper: Edition | null }
  | { demo: true; paper: Edition | ScheduleFixture | null }
)

export function DailyView({ demo, paper, message, standalone, navigation, leadAction }: DailyViewProps) {
  return (
    <main className="min-h-screen bg-[#f7f2e6] px-6 py-10 text-[#20211f]">
      <article className="mx-auto max-w-3xl">
        <header className="flex items-center justify-between border-y-4 border-double border-current py-4">
          <Link reloadDocument={standalone} to="/" className="font-serif text-3xl font-black tracking-tight">.netBall</Link>
          <Link reloadDocument={standalone} to="/games" className="text-sm underline underline-offset-4">All games →</Link>
        </header>
        {navigation}
        <p className="mt-10 font-mono text-xs font-bold uppercase tracking-widest text-[#99341f]">
          {demo ? "Fictional demo" : "Morning paper"}
          {standalone && demo && paper?.reconstructed === false && " · Published"}
          {paper?.reconstructed && " · Reconstructed"}
          {paper && <span className="inline-block"> / {paper.edition}</span>}
        </p>
        {paper && "schedule" in paper ? paper.schedule === "confirmedEmpty" ? <>
          <h1 className="my-7 font-serif text-4xl font-bold">Quiet day</h1>
          <p>No NBA games were scheduled for {paper.gameDate}.</p>
          <Link reloadDocument className="mt-6 inline-block underline underline-offset-4" to="/history">Explore team history →</Link>
        </> : <>
          <h1 className="my-7 font-serif text-4xl font-bold">Schedule unavailable</h1>
          <p role="status">We could not verify the NBA schedule for {paper.gameDate} by the morning cutoff.</p>
        </> : paper?.lead === null ? <>
          <h1 className="my-7 font-serif text-4xl font-bold">Limited edition</h1>
          <p role="status">{paper.reason}</p>
          <h2 className="mt-8 font-semibold">Final scores · {paper.gameDate}</h2>
          <ul className="mt-3 divide-y divide-current border-y border-current text-xl tabular-nums">
            {paper.results.map((result, index) => <li className="py-3" key={index}>{result}</li>)}
          </ul>
        </> : paper ? <>
          <h1 className="my-7 font-serif text-5xl font-bold leading-none tracking-tight sm:text-7xl">{paper.lead.headline}</h1>
          {paper.tagline && <p className="mb-7 break-words font-serif text-2xl italic">{paper.tagline}</p>}
          <p className="border-y border-current py-4 text-xl font-semibold tabular-nums">{paper.lead.result}</p>
          {leadAction}
          <details className="mt-6">
            <summary className="cursor-pointer font-semibold">Behind the headline</summary>
            {paper.lead.points != null && paper.lead.teammates != null && (
              <p className="mt-3">{paper.lead.points} points by the featured player + {paper.lead.teammates} by teammates = {paper.lead.points + paper.lead.teammates} team points.</p>
            )}
            <p className="mt-3 font-mono text-sm">{paper.gameDate} · Game {paper.lead.gameId}</p>
          </details>
        </> : <p role="status" className="my-8 font-serif text-3xl">{message}</p>}
      </article>
    </main>
  )
}
