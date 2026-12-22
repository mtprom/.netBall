import { useSearchParams } from "react-router-dom"
import { DailyView } from "../../src/pages/DailyPage"
import { EditionNavigation } from "../../src/pages/EditionNavigation"
import { quiet, outage, corrected, replay } from "./examples"

const chicagoTime = new Intl.DateTimeFormat("en-US", {
  timeZone: "America/Chicago", dateStyle: "long", timeStyle: "short",
})

const tipTime = new Intl.DateTimeFormat("en-US", {
  timeZone: "America/Chicago", timeStyle: "short",
})

const reconstructions = [replay, quiet, outage]
const stored = [corrected]
const editions = [...new Set([...stored, ...reconstructions].map(issue => issue.edition))].sort()

export function SlateReader() {
  const [params] = useSearchParams()
  const dates = params.getAll("date")
  const fallback = params.has("outage") ? outage.edition : quiet.edition
  const date = dates.length > 1 ? "" : dates[0] ?? fallback
  const saved = stored.find(issue => issue.edition === date)
  const revisions = params.getAll("revision")
  const original = revisions.length === 1 && revisions[0] === "1"
  const paper = revisions.length === 0
    ? saved ?? reconstructions.find(issue => issue.edition === date) ?? null
    : original && saved ? saved.correction.previous : null
  const correction = saved?.correction

  return <DailyView standalone demo paper={paper}
    navigation={<>
      <EditionNavigation date={date} editions={editions} />
      {paper?.lead && <section className="mt-6 border-y border-current py-3 text-sm">
        <h2 className="font-semibold">Final scores · {paper.gameDate}</h2>
        <ul className="flex flex-wrap gap-4 tabular-nums">
          {paper.finals.map(result => <li key={result}>{result}</li>)}
        </ul>
      </section>}
      {paper && "briefs" in paper && paper.briefs.length > 0 && <section className="mt-6">
        <h2 className="text-sm font-semibold">In brief</h2>
        <div className="grid gap-4 sm:grid-cols-2">
          {paper.briefs.slice(0, 2).map(brief =>
            <article key={brief.headline} className="border-t border-current pt-2">
              <h3 className="font-serif text-xl font-bold">{brief.headline}</h3>
              <p className="text-sm tabular-nums">{brief.result}</p>
              <p className="mt-1">{brief.fact}</p>
              <details className="mt-2 text-sm">
                <summary className="cursor-pointer font-semibold">Score checkpoints</summary>
                <ol className="mt-1 tabular-nums">
                  <li>{brief.checkpoint}</li>
                  <li>{brief.scoring}</li>
                  <li>Final · {brief.result}</li>
                </ol>
              </details>
            </article>
          )}
        </div>
      </section>}
      {paper && "fixtures" in paper && <section className="mt-6 text-sm">
        <h2 className="font-semibold">Today’s games · {paper.edition}</h2>
        <ol>
          {[...paper.fixtures].sort((a, b) => Date.parse(a.tip) - Date.parse(b.tip)).map(game =>
            <li key={game.matchup} className="py-2">
              <strong>{game.matchup}</strong> ·{" "}
              <time className="tabular-nums" dateTime={game.tip}>{tipTime.format(new Date(game.tip))} CT</time> ·{" "}
              <span>{game.venue}</span>
            </li>
          )}
        </ol>
      </section>}
      {paper && correction && <aside className="mt-6 border-l-2 border-current pl-4 text-sm">
        {original ? <>
          <strong>Original issue</strong> · <a className="underline" href={`?date=${date}`}>View corrected issue</a>
        </> : <>
          <strong>Correction</strong> · <time dateTime={correction.timestamp}>{chicagoTime.format(new Date(correction.timestamp))} CT</time>
          <p className="my-1">{correction.reason} {correction.facts}</p>
          <a className="underline" href={`?date=${date}&revision=1`}>View original issue</a>
        </>}
      </aside>}
    </>}
    message={revisions.length ? "No sample revision for this date. Choose a date to open the latest issue."
      : "No sample edition for this date. Choose February 28, March 1 or March 2, 2024."} />
}
