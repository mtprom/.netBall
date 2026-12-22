import { Link } from "react-router-dom"
import FormDots from "@/components/paper/FormDots"
import TeamMark from "@/components/paper/TeamMark"
import { teamPath } from "@/lib/links"
import { nickname, shortName, streakOf } from "@/lib/slate"
import { cutsFor, gapText, inOrder, leaderOf, rateOf, type Conference, type Order, type Rules } from "@/lib/standings"
import type { StandingsEntry } from "@/types"

type Props = { conference: Conference; rows: StandingsEntry[]; order: Order; rules: Rules | null; seven: boolean }

export default function ConferenceTable({ conference, rows, order, rules, seven }: Props) {
  const leader = leaderOf(rows)
  const sorted = inOrder(rows, order)
  const cuts = order === "pct" ? cutsFor(sorted, rules) : []
  const title = `${conference}ern Conference`
  const by = (column: Order) => (order === column ? "descending" as const : undefined)

  return (
    <section>
      <h2>{title}</h2>
      {rows.length === 0 ? <p className="copy muted">No {title} teams arrived.</p> : (
        <table className="ledger stand">
          <caption className="sr-only">{title} standings</caption>
          <thead>
            <tr>
              <th scope="col">Seed / Team</th>
              <th scope="col" aria-sort={by("wins")}><abbr title="Wins">W</abbr></th>
              <th scope="col"><abbr title="Losses">L</abbr></th>
              <th scope="col" aria-sort={by("pct")}><abbr title="Win percentage">PCT</abbr></th>
              <th scope="col"><abbr title="Games behind first">GB</abbr></th>
              <th scope="col"><abbr title="Streak">STR</abbr></th>
              <th scope="col" aria-sort={by("recent")}>{seven ? "Last 7" : "Last 10"}</th>
            </tr>
          </thead>
          <tbody>
            {sorted.map((row, i) => {
              const run = streakOf(row.streak)
              return (
                <tr key={row.team.id} className={i + 1 === cuts[0] ? "cut" : i + 1 === cuts[1] ? "cut last" : undefined}>
                  <th scope="row">
                    <Link to={teamPath(row.team.id)}>
                      <small>{row.confRank || "–"}</small>
                      <TeamMark id={row.team.id} />
                      <span className="full">{nickname(row.team)}</span>
                      <abbr className="brief" title={nickname(row.team)}>{shortName(row.team)}</abbr>
                    </Link>
                  </th>
                  <td>{row.wins}</td>
                  <td>{row.losses}</td>
                  <td className="strong">{rateOf(row).toFixed(3).replace(/^0/, "")}</td>
                  <td>{gapText(row, leader)}</td>
                  <td className={run ? (run.won ? "win" : "loss") : undefined}>{run ? `${run.won ? "W" : "L"}${run.length}` : "–"}</td>
                  <td>{seven ? <FormDots form={row.lastSeven!.slice(-7)} /> : row.last10.replace("-", "–") || "–"}</td>
                </tr>
              )
            })}
          </tbody>
        </table>
      )}
    </section>
  )
}
