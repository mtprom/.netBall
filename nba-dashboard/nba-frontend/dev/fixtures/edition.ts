// Sample editions written from the simulated league. Wording and selection are stand-ins:
// ranking, claims and publishing belong to the editorial services.
import { TEAM_INFO } from "../../src/data/teams"
import type { EditionListing, Paper, Result, Story } from "../../src/types/daily"
import { addDays, type League, type Line, type SimGame, type SimPlayer } from "./league"

type Input = { league: League; result: (g: SimGame) => Result; chicago: string }
type Entry = { game: SimGame; line: Line; player: SimPlayer; home: boolean }

const last = (name: string) => name.split(" ").pop()!
const short = (day: string) => new Intl.DateTimeFormat("en-US", { month: "short", day: "numeric", timeZone: "UTC" }).format(new Date(day))
const nick = (id: number) => TEAM_INFO[id].name
const SOURCE = ["Sample evidence from the fictional league in this preview."]

export function editionCalendar({ league, chicago }: Input): { editions: EditionListing[] } {
  const days = [...new Set(league.games.filter(g => g.season === league.current).map(g => addDays(g.date, 1)))].filter(day => day <= chicago)
  return { editions: days.map(date => ({ date, status: "complete" as const, reconstructed: date < addDays(chicago, -9) })) }
}

/** `corrected` gives each issue with a lead a second version. The first misprints one assist total. */
export function editionFor(input: Input, date: string, state: string, revision: string | null = null): Paper | null {
  const paper = latestFor(input, date, state)
  const lead = paper?.stories[0], assists = lead?.figure?.line?.match(/(\d+) AST/)
  if (state !== "corrected" || !paper || !lead || !assists) return revision === null ? paper : null
  if (revision !== null && revision !== "1" && revision !== "2") return null
  const right = Number(assists[1]), wrong = right + 1
  if (revision !== "1") return { ...paper, revision: { number: 2, latest: 2, correction: { at: `${date}T15:15:00Z`, reason: "The scorer took back an assist.", facts: `That changes ${lead.playerName} from ${wrong} to ${right} assists.` } } }
  const old = (text: string) => text.replace(`${right} assists`, `${wrong} assists`).replace(`${right} AST`, `${wrong} AST`)
  const rows = lead.evidence!.rows.map(row => row[0] === short(paper.gameDate) ? row.map((cell, i) => i === 4 ? wrong : cell) : row)
  const first: Story = { ...lead, deck: old(lead.deck), figure: { ...lead.figure!, line: old(lead.figure!.line!) }, evidence: { ...lead.evidence!, rows } }
  return { ...paper, stories: [first, ...paper.stories.slice(1)], revision: { number: 1, latest: 2, correction: null } }
}

// Stand-in for discovery's choice, following the P2 thresholds for a run and a breakout.
function artFor(scores: number[]): Story["art"] {
  const mean = (list: number[]) => list.reduce((a, b) => a + b, 0) / list.length
  const before = scores.slice(0, -1), earlier = scores.slice(0, -3), recent = scores.slice(-3), points = scores[scores.length - 1]
  if (earlier.length >= 5 && recent.every(n => n >= 20 && n >= mean(earlier) + 10)) return { graphic: "run", scores }
  if (before.length >= 5 && points > Math.max(...before)) return { graphic: "breakout", scores }
  return null
}

function latestFor({ league, result, chicago }: Input, date: string, state: string): Paper | null {
  if (date > chicago || !league.games.some(g => g.season === league.current && g.date < date)) return null
  const gameDate = addDays(date, -1)
  const slate = league.games.filter(g => g.date === gameDate)
  const base = { edition: date, gameDate, reconstructed: date < addDays(chicago, -9), note: null }
  if (state === "unconfirmed") return { ...base, status: "limited", schedule: "unconfirmed", reason: null, stories: [], finals: [] }
  if (slate.length === 0) return { ...base, status: "complete", schedule: "confirmedEmpty", reason: null, stories: [], finals: [] }
  const finals = slate.map(g => `${TEAM_INFO[g.away].abbreviation} ${g.as} · ${TEAM_INFO[g.home].abbreviation} ${g.hs}`)
  if (state === "partial") return { ...base, status: "limited", schedule: "played", reason: "One box score is still being checked, so this edition carries verified finals only.", stories: [], finals }
  if (state === "unranked") return { ...base, status: "complete", schedule: "played", reason: null, stories: [], finals }

  const players = new Map(league.players.map(p => [p.id, p]))
  const entries = (list: SimGame[]): Entry[] => list.flatMap(game => (game.box ?? []).flatMap((side, k) => side.map(line => ({ game, line, player: players.get(line.playerId)!, home: k === 0 }))))
  const season = league.games.filter(g => g.season === league.current && g.date <= gameDate)
  const all = entries(season)
  const best = entries(slate).sort((a, b) => b.line.pts - a.line.pts)
  const opponent = (e: Entry) => (e.home ? e.game.away : e.game.home)
  const score = (e: Entry) => (e.home ? [e.game.hs, e.game.as] : [e.game.as, e.game.hs])
  const against = (e: Entry) => `${e.home ? "" : "at "}${TEAM_INFO[opponent(e)].abbreviation}`

  function scoring(e: Entry): Story {
    const [mine, theirs] = score(e), { pts, reb, ast, blk } = e.line, won = mine > theirs
    const own = all.filter(x => x.player.id === e.player.id).sort((a, b) => b.line.pts - a.line.pts)
    const reached = all.filter(x => x.line.pts >= pts).length
    const rank = own.findIndex(x => x.game.id === e.game.id) + 1
    const first = reached === 1
    return {
      id: `${date}-${e.game.id}-${e.player.id}`, place: TEAM_INFO[e.player.team].city,
      headline: first ? `${last(e.player.name)} scores ${pts}. Nobody has more.` : `${last(e.player.name)}’s ${pts} ${won ? `lift the ${nick(e.player.team)} past the ${nick(opponent(e))}` : `aren’t enough against the ${nick(opponent(e))}`}`,
      deck: first ? `${e.player.name} set the league’s season high as the ${nick(e.player.team)} ${won ? "beat" : "lost to"} the ${nick(opponent(e))} ${Math.max(mine, theirs)}–${Math.min(mine, theirs)}.` : `${e.player.name} had ${pts} points, ${reb} rebounds and ${ast} assists in a ${Math.max(mine, theirs)}–${Math.min(mine, theirs)} ${won ? "win" : "loss"}.`,
      body: [
        `The other ${nick(e.player.team)} combined for ${mine - pts} of the team’s ${mine} points.`,
        rank === 1 ? `It was the highest total in any of the ${own.length} games ${last(e.player.name)} has played this season. The previous best was ${own[1]?.line.pts ?? 0}, on ${short(own[1]?.game.date ?? gameDate)}.` : `${last(e.player.name)} has reached ${pts} ${own.filter(x => x.line.pts >= pts).length} times in ${own.length} games this season.`,
      ],
      game: result(e.game), gameId: e.game.id, teamId: e.player.team, playerId: e.player.id, playerName: e.player.name,
      figure: { value: String(pts), label: "Points", line: `${pts} PTS  ${reb} REB  ${ast} AST${blk ? `  ${blk} BLK` : ""}` },
      split: [{ label: last(e.player.name), value: pts }, { label: "Teammates", value: mine - pts }],
      art: artFor(all.filter(x => x.player.id === e.player.id).sort((a, b) => a.game.date.localeCompare(b.game.date)).map(x => x.line.pts)),
      evidence: { title: `${e.player.name}’s five best scoring games`, sample: `${own.length} regular-season games through ${short(gameDate)}. ${reached === 1 ? "No other player has matched this total." : `${reached} performances league-wide have reached ${pts} points.`}`, columns: ["Date", "Opp.", "PTS", "REB", "AST", "Result"], strong: 2, rows: own.slice(0, 5).map(x => [short(x.game.date), against(x), x.line.pts, x.line.reb, x.line.ast, `${score(x)[0] > score(x)[1] ? "W" : "L"} ${score(x)[0]}–${score(x)[1]}`]) },
      related: [], sources: SOURCE,
    }
  }

  const stories: Story[] = []
  for (const e of best) if (stories.length < 4 && !stories.some(s => s.gameId === e.game.id)) stories.push(scoring(e))

  const close = [...slate].sort((a, b) => Math.abs(a.hs - a.as) - Math.abs(b.hs - b.as))[0]
  const winner = close.hs > close.as ? close.home : close.away, loser = winner === close.home ? close.away : close.home, gap = Math.abs(close.hs - close.as)
  const periods = close.hp.length
  stories.push({
    id: `${date}-${close.id}-finish`, place: TEAM_INFO[winner].city, headline: `The ${nick(winner)} survive by ${gap}`, deck: `${TEAM_INFO[winner].fullName} beat ${TEAM_INFO[loser].fullName} ${Math.max(close.hs, close.as)}–${Math.min(close.hs, close.as)} in the closest game of the night.`,
    body: [periods > 4 ? "It took overtime to settle it." : `The final period finished ${close.ap[periods - 1]}–${close.hp[periods - 1]}, ${TEAM_INFO[close.away].abbreviation} first.`],
    game: result(close), gameId: close.id, teamId: winner, playerId: null, playerName: null, figure: { value: String(gap), label: gap === 1 ? "Point margin" : "Point margin" }, split: null,
    evidence: { title: "Points by period", sample: `${periods} periods, from the box score.`, columns: ["Team", ...close.hp.map((_, i) => (i < 4 ? `Q${i + 1}` : i === 4 ? "OT" : `${i - 3}OT`)), "Total"], strong: periods + 1, rows: [[nick(close.away), ...close.ap, close.as], [nick(close.home), ...close.hp, close.hs]] },
    related: [], sources: SOURCE,
  })

  const runs = Object.keys(TEAM_INFO).map(Number).map(id => {
    const list = season.filter(g => g.home === id || g.away === id).reverse()
    const stop = list.findIndex(g => (g.home === id) !== (g.hs > g.as))
    return { id, list, run: stop < 0 ? list.length : stop }
  }).filter(x => x.list[0]?.date === gameDate).sort((a, b) => b.run - a.run)[0]
  if (runs?.run >= 3) stories.push({
    id: `${date}-streak-${runs.id}`, place: TEAM_INFO[runs.id].city, headline: `${runs.run} straight for the ${nick(runs.id)}`, deck: `The ${nick(runs.id)} own the longest active streak among teams that played ${short(gameDate)}.`,
    body: [`They have outscored opponents by ${runs.list.slice(0, runs.run).reduce((s, g) => s + Math.abs(g.hs - g.as), 0)} points across the ${runs.run} wins.`],
    game: result(runs.list[0]), gameId: runs.list[0].id, teamId: runs.id, playerId: null, playerName: null, figure: { value: String(runs.run), label: "Straight wins" }, split: null,
    evidence: { title: "Every win in the streak", sample: `${runs.run} games, latest first.`, columns: ["Date", "Opp.", "Result", "Margin"], strong: 3, rows: runs.list.slice(0, runs.run).map(g => [short(g.date), `${g.home === runs.id ? "" : "at "}${TEAM_INFO[g.home === runs.id ? g.away : g.home].abbreviation}`, `W ${Math.max(g.hs, g.as)}–${Math.min(g.hs, g.as)}`, `+${Math.abs(g.hs - g.as)}`]) },
    related: [], sources: SOURCE,
  })

  for (const s of stories) s.related = stories.filter(o => o.id !== s.id && (o.gameId === s.gameId || o.teamId === s.teamId)).map(o => o.id)
  return { ...base, status: "complete", schedule: "played", reason: null, stories, finals }
}
