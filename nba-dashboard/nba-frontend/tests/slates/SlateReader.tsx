import { useSearchParams } from "react-router-dom"
import { DailyView } from "../../src/pages/DailyPage"
import { EditionNavigation } from "../../src/pages/EditionNavigation"
import { quiet, outage, published, replay } from "./examples"

const reconstructions = [replay, quiet, outage]
const stored = [published]
const editions = [...new Set([...stored, ...reconstructions].map(issue => issue.edition))].sort()

export function SlateReader() {
  const [params] = useSearchParams()
  const dates = params.getAll("date")
  const fallback = params.has("outage") ? outage.edition : quiet.edition
  const date = dates.length > 1 ? "" : dates[0] ?? fallback
  const paper = stored.find(issue => issue.edition === date)
    ?? reconstructions.find(issue => issue.edition === date)
    ?? null

  return <DailyView standalone demo paper={paper}
    navigation={<EditionNavigation date={date} editions={editions} />}
    message="No sample edition for this date. Choose February 28, March 1 or March 2, 2024." />
}
