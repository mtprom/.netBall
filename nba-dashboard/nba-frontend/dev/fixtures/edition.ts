// Edition files for the sample site, in the published format (ops/EDITION-FORMAT.md). The league is
// made up, and the wording copies what the desk's engine writes so the preview shows a real paper.
import { TEAM_INFO } from "../../src/data/teams"
import type { Paper, Result, Story } from "../../src/types/daily"
import { addDays, type League, type SimGame, type SimPlayer } from "./league"

type Input = { league: League; result: (g: SimGame) => Result; chicago: string }
type Appearance = { game: SimGame; player: SimPlayer; points: number }
type Candidate = { story: Story; score: number }

const MAX_STORIES = 3
const day = (date: string) => new Intl.DateTimeFormat("en-US", { month: "short", day: "numeric", timeZone: "UTC" }).format(new Date(date))
const code = (id: number) => TEAM_INFO[id].abbreviation
const line = (g: SimGame) => `${code(g.away)} ${g.as} · ${code(g.home)} ${g.hs}`
const average = (list: number[]) => (list.reduce((a, b) => a + b, 0) / list.length).toFixed(1)
/** Own score, opponent's score and the opponent, from one team's side. */
const side = (g: SimGame, team: number) => g.home === team ? [g.hs, g.as, g.away] : [g.as, g.hs, g.home]
const outcome = (g: SimGame, team: number) => {
  const [own, other, opponent] = side(g, team)
  return `${TEAM_INFO[team].city} ${own > other ? "beat" : "lost to"} ${TEAM_INFO[opponent].city} ${Math.max(own, other)}–${Math.min(own, other)}.`
}

export function editionFile({ league, result, chicago }: Input, date: string, state: string) {
  const gameDate = addDays(date, -1)
  const season = league.games.filter(g => g.season === league.current && g.date <= gameDate)
  if (date > chicago || !season.length) return null
  const slate = season.filter(g => g.date === gameDate)
  const file = (paper: Pick<Paper, "status" | "schedule" | "reason" | "stories" | "finals"> & Partial<Paper>) => ({
    schemaVersion: 2, source: "fictional", version: `sample-${date}`, edition: date, gameDate, reconstructed: false, note: null, onThisDay: thisDay(league, date, result), teamStories: null, ...paper,
  })
  const finals = slate.map(line)
  if (state === "unconfirmed") return file({ status: "limited", schedule: "unconfirmed", reason: null, stories: [], finals: [] })
  if (!slate.length) return file({ status: "complete", schedule: "confirmedEmpty", reason: null, stories: [], finals: [] })
  if (state === "partial") return file({ status: "limited", schedule: "played", reason: `One of ${slate.length} box scores didn’t pass our checks by the morning cutoff, so this edition carries verified finals only.`, stories: [], finals })

  const played = new Map<number, Appearance[]>()
  const players = new Map(league.players.map(p => [p.id, p]))
  for (const game of season) for (const row of game.box?.flat() ?? [])
    played.set(row.playerId, [...played.get(row.playerId) ?? [], { game, player: players.get(row.playerId)!, points: row.pts }])

  const picks: Candidate[] = state === "unranked" ? [] : [...played.values()]
    .filter(games => games.at(-1)!.game.date === gameDate).flatMap(games => playerStory(games, date, result))
  const close = slate.find(g => Math.abs(g.hs - g.as) === 1)
  if (close && state !== "unranked") picks.push(finish(close, date, result))

  const stories = picks.sort((a, b) => b.score - a.score).slice(0, MAX_STORIES).map(pick => pick.story)
  for (const story of stories) story.related = stories.filter(s => s !== story && (s.gameId === story.gameId || s.teamId === story.teamId)).map(s => s.id)
  // Every team that played has a story. The best pick about it, or a report of its game.
  const teamStories = slate.flatMap(game => [game.away, game.home].map(team =>
    picks.find(pick => pick.story.teamId === team)?.story ?? report(game, team, players, date, result)))
    .filter(story => !stories.some(printed => printed.id === story.id))
    .map(story => ({ ...story, related: stories.filter(s => s.gameId === story.gameId || s.teamId === story.teamId).map(s => s.id) }))
  return file({ status: "complete", schedule: "played", reason: null, stories, finals, teamStories })
}

function playerStory(games: Appearance[], date: string, result: Input["result"]): Candidate[] {
  const { game, player, points } = games.at(-1)!
  const scores = games.map(g => g.points), before = scores.slice(0, -1), earlier = scores.slice(0, -3), recent = scores.slice(-3)
  if (before.length < 5) return []
  const high = Math.max(...before), mean = Number(average(before))
  const told = points >= 20 && points > high
    ? { angle: "season-high", graphic: "breakout" as const, score: 60 + points - high, headline: `${player.name} scored ${points}, topping a personal season high of ${high}`, support: `In the previous ${before.length} regular-season appearances, ${player.name} topped out at ${high} points.` }
    : earlier.length >= 5 && recent.every(n => n >= 20 && n >= Number(average(earlier)) + 10)
      ? { angle: "streak", graphic: "run" as const, score: 70, headline: `${player.name} scored at least ${Math.min(...recent)} in 3 straight games played`, support: `${player.name} averaged ${average(recent)} points over the last 3 regular-season appearances, up from ${average(earlier)} points over the preceding ${earlier.length}.` }
      : mean >= 20 && points <= mean - 18
        ? { angle: "slump", graphic: "drop" as const, score: 40 + mean - points, headline: `${player.name} scored ${points} after averaging ${average(before)} over ${before.length} games`, support: `${player.name} averaged ${average(before)} points per game over the previous ${before.length} regular-season appearances.` }
        : null
  if (!told) return []
  const [own] = side(game, player.team)
  return [{ score: told.score, story: {
    id: `${date}-${game.id}-${told.angle}-${player.id}`, place: TEAM_INFO[player.team].city, headline: told.headline,
    deck: `${outcome(game, player.team)} ${told.support}`,
    body: [`The rest of the team combined for ${own - points} points.`],
    game: result(game), resultText: line(game), gameId: game.id, teamId: player.team, playerId: player.id, playerName: player.name,
    figure: { value: String(points), label: "Points" }, split: [{ label: player.name, value: points }, { label: "Teammates", value: own - points }],
    art: { graphic: told.graphic, scores },
    evidence: {
      title: `${player.name}’s latest games`, sample: `The latest ${Math.min(6, games.length)} of ${games.length} regular-season games through ${day(game.date)}.`,
      columns: ["Date", "Opp.", "PTS", "Result"], strong: 2,
      rows: games.slice(-6).reverse().map(g => {
        const [mine, theirs, opponent] = side(g.game, player.team)
        return [day(g.game.date), g.game.home === player.team ? code(opponent) : `at ${code(opponent)}`, g.points, `${mine > theirs ? "W" : "L"} ${mine}–${theirs}`]
      }),
    },
    related: [], sources: ["Fictional sample data."],
  } }]
}

/** The biggest game on this month and day in an earlier year, among games with a box score. */
function thisDay({ games, players }: League, date: string, result: Input["result"]): Story | null {
  const [top] = games.filter(g => g.box && g.date < date && g.date.slice(4) === date.slice(4))
    .flatMap(game => game.box!.flat().map(row => ({ game, row }))).sort((a, b) => b.row.pts - a.row.pts)
  const player = players.find(p => p.id === top?.row.playerId)
  if (!top || !player || top.row.pts < 25) return null
  const { game, row } = top, team = game.box![0].includes(row) ? game.home : game.away
  const [own] = side(game, team), city = TEAM_INFO[team].city
  return {
    id: `${date}-${game.id}-on-this-day-${player.id}`, place: city, headline: `${player.name} scored ${row.pts} on this day in ${game.date.slice(0, 4)}`,
    deck: `${outcome(game, team)} ${player.name} scored ${row.pts} points for ${city}, and the rest of the team combined for ${own - row.pts}.`, body: [],
    game: result(game), resultText: line(game), gameId: game.id, teamId: team, playerId: player.id, playerName: player.name,
    figure: { value: String(row.pts), label: "Points" }, split: [{ label: player.name, value: row.pts }, { label: "Teammates", value: own - row.pts }], art: null,
    evidence: { title: `${city} scoring`, sample: `Every ${city} player who scored on ${day(game.date)}, ${game.date.slice(0, 4)}.`, columns: ["Player", "PTS"], strong: 1,
      rows: [...game.box![team === game.home ? 0 : 1].filter(line => line.pts > 0).sort((a, b) => b.pts - a.pts).map(line => [players.find(p => p.id === line.playerId)!.name, line.pts]), ["Team total", own]] },
    related: [], sources: ["Fictional sample data."],
  }
}

function report(game: SimGame, team: number, players: Map<number, SimPlayer>, date: string, result: Input["result"]): Story {
  const [own, other, opponent] = side(game, team), city = TEAM_INFO[team].city, name = (id: number) => players.get(id)!.name
  const rows = [...game.box![team === game.home ? 0 : 1]].filter(row => row.pts > 0).sort((a, b) => b.pts - a.pts)
  const rivals = [...game.box![team === game.home ? 1 : 0]].sort((a, b) => b.pts - a.pts)
  const [top] = rows
  return {
    id: `${date}-${game.id}-report-${top.playerId}`, place: city, headline: `${name(top.playerId)} led ${city} with ${top.pts} in a ${own > other ? "win over" : "loss to"} ${TEAM_INFO[opponent].city}`,
    deck: `${outcome(game, team)} ${name(top.playerId)} scored ${top.pts} points for ${city}, and the rest of the team combined for ${own - top.pts}.`,
    body: [`${name(rivals[0].playerId)} led ${TEAM_INFO[opponent].city} with ${rivals[0].pts} points.`],
    game: result(game), resultText: line(game), gameId: game.id, teamId: team, playerId: top.playerId, playerName: name(top.playerId),
    figure: { value: String(top.pts), label: "Points" }, split: [{ label: name(top.playerId), value: top.pts }, { label: "Teammates", value: own - top.pts }], art: null,
    evidence: { title: `${city} scoring`, sample: `Every ${city} player who scored on ${day(game.date)}.`, columns: ["Player", "PTS"], strong: 1,
      rows: [...rows.map(row => [name(row.playerId), row.pts]), ["Team total", own]] },
    related: [], sources: ["Fictional sample data."],
  }
}

function finish(game: SimGame, date: string, result: Input["result"]): Candidate {
  const winner = game.hs > game.as ? game.home : game.away
  const [own, other, loser] = side(game, winner)
  return { score: 50, story: {
    id: `${date}-${game.id}-finish-${winner}`, place: TEAM_INFO[winner].city, headline: `${code(winner)} won by a single point`, deck: outcome(game, winner), body: [],
    game: result(game), resultText: line(game), gameId: game.id, teamId: winner, playerId: null, playerName: null,
    figure: { value: "1", label: "Point margin" }, split: null, art: null,
    evidence: { title: "Final score", sample: "Each total is the sum of that team’s box score.", columns: ["Team", "PTS"], strong: 1, rows: [[TEAM_INFO[winner].city, own], [TEAM_INFO[loser].city, other]] },
    related: [], sources: ["Fictional sample data."],
  } }
}
