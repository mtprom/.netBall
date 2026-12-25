import type { Loaded } from "../../hooks/useRequest"
import { chicagoDate, formatDay } from "../../lib/format"
import type { StandingsEntry } from "../../types"
import { Notice } from "../paper/States"

const LEAGUE_SIZE = 30
// The table refreshes every morning. After a day and a half it missed a refresh.
const OLD = 36 * 36e5

export default function StandingsNotice({ request }: { request: Loaded<StandingsEntry[]> }) {
  const { data, state, retry, refreshing } = request
  const refresh = { onRetry: retry, busy: refreshing }
  const failed = state === "error"
  if (!data) return failed ? <Notice {...refresh}>Standings didn’t load.</Notice> : null
  const updatedAt = data[0]?.updatedAt
  const old = updatedAt && Date.now() - Date.parse(updatedAt) > OLD
  if (!failed && !old && data.length >= LEAGUE_SIZE) return null
  return (
    <Notice {...refresh}>
      {failed && "The latest refresh failed. These standings may be out of date. "}
      {!data.length ? "No team records are available yet." : data.length < LEAGUE_SIZE && <>{data.length} of {LEAGUE_SIZE} teams arrived. Missing teams are left out. </>}
      {old && <>These standings were last refreshed on {formatDay(chicagoDate(new Date(updatedAt)), { month: "long", day: "numeric" })}. Later results may be missing.</>}
    </Notice>
  )
}
