import TeamMark from "@/components/paper/TeamMark"
import { totalRecord, rateOf } from "@/lib/archive"
import { percent, plural } from "@/lib/format"
import { erasIn, spanText } from "@/lib/franchise"
import type { HistoryFilter, HistoryMetrics, SeasonStatDatum } from "@/types/history"

type Props = { filter: HistoryFilter; metrics: HistoryMetrics; seasons: SeasonStatDatum[] }

export default function ArchiveSummary({ filter, metrics, seasons }: Props) {
  const record = filter.teamId === null ? null : totalRecord(seasons)
  const numbers = [
    ...(record ? [["Record", `${record.wins.toLocaleString("en-US")}–${record.losses.toLocaleString("en-US")}`], ["Win rate", percent(rateOf(record))]] : []),
    ["Games", metrics.totalGames.toLocaleString("en-US")],
    ["Avg. margin", metrics.avgMarginOfVictory.toFixed(1)],
  ]
  return (
    <section className="archive-summary" aria-label="Totals for these seasons">
      <div>
        {filter.teamId !== null && <TeamMark id={filter.teamId} size={72} label={erasIn(filter.teamId, filter.fromSeason, filter.toSeason).pop()?.abbreviation} />}
        <div>
          <p className="kicker">Regular season / {plural(metrics.seasonsCovered, "season")}</p>
          <h2>{spanText(filter.fromSeason, filter.toSeason)}</h2>
        </div>
      </div>
      <dl>{numbers.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
    </section>
  )
}
