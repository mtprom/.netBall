import { ReadingRoom, type Issue } from "../../src/ReadingRoom"
import { EditionNavigation } from "../../src/pages/EditionNavigation"
import { issue } from "./issue"

const issues: Issue[] = [
  {
    date: "2024-02-28",
    articles: [{
      id: "lake", decision: "qualified",
      headline: "Lake wins in overtime",
      body: "Lake and Bay finished regulation tied at 96. Lake scored the first eight points in overtime and held on to win 108–103.",
    }],
  },
  issue,
  {
    date: "2024-03-02",
    articles: [{
      id: "vale", decision: "qualified",
      headline: "Vale scores 30 in his first start",
      body: "Theo Vale made six threes and finished with 30 points as Dune beat Pine 110–104.",
    }],
  },
]
const editions = issues.map(item => item.date).sort()

export function RoomReader({ search }: { search: string }) {
  const dates = new URLSearchParams(search).getAll("date")
  const date = dates.length > 1 ? "" : dates[0] ?? issue.date
  const selected = issues.find(item => item.date === date)

  return <>
    <EditionNavigation date={date} editions={editions} />
    {selected ? <ReadingRoom issue={selected} /> : <main>
      <h1>Reading Room</h1>
      <p>No fictional issue for this date. Choose another edition.</p>
    </main>}
  </>
}
