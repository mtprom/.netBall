import { Link } from "react-router-dom"
import FormDots from "@/components/paper/FormDots"
import { Club } from "@/components/paper/TeamMark"
import { plural } from "@/lib/format"
import type { Run } from "@/lib/form"
import { teamPath } from "@/lib/links"
import { nickname } from "@/lib/slate"

export default function WinningStreaks({ runs, more }: { runs: Run[]; more: number }) {
  const full = runs.every(run => run.row.lastSeven)
  return (
    <>
      <ul className="streaks">
        {runs.map(({ row, length, form }) => (
          <li key={row.team.id}>
            <Link to={teamPath(row.team.id)}>
              <Club id={row.team.id} label={nickname(row.team)} />
              <FormDots form={form} />
              <b><span aria-hidden="true">W{length}</span><span className="sr-only">Won {length} straight</span></b>
            </Link>
          </li>
        ))}
      </ul>
      <p className="form-key">
        <span><span className="form" aria-hidden="true"><i className="W" /></span> Win</span>
        <span><span className="form" aria-hidden="true"><i className="L" /></span> Loss</span>
        <span>{full ? "Last seven, latest on the right" : "Latest on the right"}</span>
      </p>
      {more > 0 && <p><small>{plural(more, "more team")} {more === 1 ? "has" : "have"} won at least two in a row.</small></p>}
    </>
  )
}
