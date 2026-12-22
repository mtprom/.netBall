import Icon from "@/components/paper/Icon"
import { perGame, RECENT_STATS } from "@/lib/appearances"
import type { Pair } from "@/lib/compare"
import type { PlayerHistoryGame } from "@/types/player-history"

type Props = { names: Pair<string>; games: Pair<PlayerHistoryGame[]>; onSwap: () => void }

/** Four averages side by side. Bars share a scale within each statistic. */
export default function Measures({ names, games, onSwap }: Props) {
  return (
    <section className="measures" aria-labelledby="measures-title">
      <div className="measures-head">
        <h2 id="measures-title" className="kicker">Per game</h2>
        <button type="button" className="link" onClick={onSwap}><Icon name="swap" /> Swap<span className="sr-only"> sides</span></button>
      </div>
      <ul>
        {RECENT_STATS.map(({ value: stat, title }) => {
          const values = games.map(list => perGame(list, stat))
          const text = values.map(value => (value === null ? "–" : value.toFixed(1)))
          const top = Math.max(...values.map(value => value ?? 0))
          return (
            <li key={stat}>
              <span className="sr-only">{title}: {names.map((name, i) => `${name} ${values[i] === null ? "no data" : text[i]}`).join(", ")}</span>
              <div aria-hidden="true"><strong>{text[0]}</strong><small>{title}</small><strong>{text[1]}</strong></div>
              <div aria-hidden="true" className="twobars">{values.map((value, i) => <i key={i} style={{ width: `${top ? ((value ?? 0) / top) * 100 : 0}%` }} />)}</div>
            </li>
          )
        })}
      </ul>
    </section>
  )
}
