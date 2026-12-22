import { ScoringArt } from "../../src/components/ScoringArt"

const date = "2024-02-29"
const rivers = { date, player: "Sam Rivers", team: "FOX", scores: [11, 14, 9, 18, 13, 54], color: "#963119" }
const lake = { date, player: "Alex Lake", team: "ELM", scores: [8, 14, 12, 6, 10, 20, 25, 24], color: "#15524a" }
const hill = { date, player: "Jo Hill", team: "ASH", scores: [22, 25, 28, 21, 24, 0], color: "#384678" }

export function Edition() {
  return <main>
    <header><strong>.netBall</strong> Fictional edition · March 1, 2024</header>
    <section aria-label="February 29 finals">
      <b>OAK 98 · FOX 102</b><b>BAY 107 · ELM 116</b><b>SEA 109 · ASH 108</b>
    </section>
    <article>
      <h1>Rivers scores 54, six more than his teammates combined</h1>
      <ScoringArt graphic="points-poster" evidence={rivers} />
      <p>FOX needed nearly every point. Rivers tripled his best score from the previous five games in a four-point win over OAK.</p>
      <details><summary>See the breakout game by game</summary>
        <ScoringArt graphic="breakout" evidence={rivers} />
      </details>
    </article>
    <aside>
      <article>
        <h2>Three straight at 20 or more for Lake</h2>
        <ScoringArt graphic="run" evidence={lake} />
        <p>Lake scored 24 against BAY after putting up 20 and 25 in his previous two outings.</p>
      </article>
      <article>
        <h2>Hill goes scoreless in a one-point loss</h2>
        <ScoringArt graphic="drop" evidence={hill} />
        <p>Hill had averaged 24 over five games before the loss to SEA.</p>
      </article>
    </aside>
    <footer><h2>March 1 · Up next</h2>
      <p>FOX at ELM · Rivers and Lake meet after combining for 78 points in separate wins.</p>
      <p>ASH at OAK · Both teams look to bounce back after narrow losses.</p>
    </footer>
  </main>
}
