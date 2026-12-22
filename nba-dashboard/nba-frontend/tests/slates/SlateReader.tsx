import { useSearchParams } from "react-router-dom"
import { DailyView } from "../../src/pages/DailyPage"
import { EditionNavigation } from "../../src/pages/EditionNavigation"
import { quiet, outage } from "./examples"

const issues = [quiet, outage]

export function SlateReader() {
  const [params] = useSearchParams()
  const dates = params.getAll("date")
  const fallback = params.has("outage") ? outage.edition : quiet.edition
  const date = dates.length > 1 ? "" : dates[0] ?? fallback
  const paper = issues.find(issue => issue.edition === date) ?? null

  return <DailyView standalone demo paper={paper}
    navigation={<EditionNavigation date={date} editions={issues.map(issue => issue.edition)} />}
    message="No sample edition for this date. Choose March 1 or 2, 2024." />
}
