import type { ReactNode } from "react"
import TeamMark from "@/components/paper/TeamMark"
import { longName, phaseOf, shortName, tipoff, whenText } from "@/lib/slate"
import type { UpcomingGame } from "@/types"

type Props = { games: UpcomingGame[]; selectedId: string; allPm: boolean; onSelect: (id: string) => void }

export default function Slate({ games, selectedId, allPm, onSelect }: Props) {
  function when(entry: UpcomingGame): ReactNode {
    const phase = phaseOf(entry)
    if (phase === "scheduled") return allPm ? tipoff(entry)!.replace(" PM", "") : tipoff(entry)
    return { tbd: "TBD", started: "Under way", unconfirmed: "Check back", final: "Final", postponed: "Postponed" }[phase]
  }
  return (
    <ul className="slate">
      {games.map(entry => {
        const { game, homeTeam, visitorTeam } = entry
        const phase = phaseOf(entry), scored = phase === "final" || phase === "started"
        const join = game.neutralSite ? "vs." : "at"
        const score = (own: number, other: number) => scored && <span className={phase === "final" && own < other ? "muted" : undefined}>{own}</span>
        const label = [
          `${longName(visitorTeam)}${scored ? ` ${game.visitorScore}` : ""} ${join} ${longName(homeTeam)}${scored ? ` ${game.homeScore}` : ""}`,
          whenText(entry),
          game.neutralSite && "neutral site",
        ].filter(Boolean).join(", ")
        return (
          <li key={game.id}>
            <button type="button" className={phase === "postponed" ? "fixture off" : "fixture"} aria-pressed={game.id === selectedId} aria-label={label} onClick={() => onSelect(game.id)}>
              <span className="side"><TeamMark id={visitorTeam.id} size={25} />{shortName(visitorTeam)} {score(game.visitorScore, game.homeScore)}</span>
              <small>{join}</small>
              <span className="side"><TeamMark id={homeTeam.id} size={25} />{shortName(homeTeam)} {score(game.homeScore, game.visitorScore)}</span>
              <b className={phase === "scheduled" || phase === "tbd" ? undefined : "word"}>{when(entry)}</b>
            </button>
          </li>
        )
      })}
    </ul>
  )
}
