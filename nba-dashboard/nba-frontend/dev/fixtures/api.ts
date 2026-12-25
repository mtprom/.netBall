// Serves the fictional league over the application's HTTP contracts during `npm run dev:fixtures`.
// "Existing" routes copy the response shapes of the ASP.NET controllers. "Proposed" routes are
// the redesign's requested contracts (docs: src/api/pending.ts).
import type { IncomingMessage, ServerResponse } from "node:http"
import type { Plugin, PreviewServer } from "vite"
import { TEAM_INFO } from "../../src/data/teams"
import { addDays, buildLeague, teamIds, zoneDate, type Line, type SimGame } from "./league"
import { SOURCED } from "./sourced"
import type { GameDetail } from "../../src/types/game"
import { editionCalendar, editionFor } from "./edition"

type Scenario = "ok" | "error" | "empty" | "slow" | "partial" | "stale" | "delayed" | "current" | "live" | "sourced" | "unconfirmed" | "corrected" | "unboxed" | "unranked"
const round = (v: number, d = 1) => Math.round(v * 10 ** d) / 10 ** d
const mean = (a: number[]) => (a.length ? a.reduce((s, v) => s + v, 0) / a.length : 0)
const label = (y: number) => `${y}-${String((y + 1) % 100).padStart(2, "0")}`
export const team = (id: number) => ({ id, ...TEAM_INFO[id] })

export function createApi(now = new Date()) {
  const league = buildLeague(now)
  const { games, players, current, today } = league
  const player = new Map(players.map(p => [p.id, p]))
  const newest = [...games].reverse()
  const has = (g: SimGame, id: number) => g.home === id || g.away === id
  const won = (g: SimGame, id: number) => (g.home === id) === (g.hs > g.as)
  const mine = (g: SimGame, id: number) => (g.home === id ? [g.hs, g.as] : [g.as, g.hs])
  const seasonGames = (id: number, year = current) => newest.filter(g => g.season === year && has(g, id))
  const record = (list: SimGame[], id: number) => { const w = list.filter(g => won(g, id)).length; return { wins: w, losses: list.length - w } }
  const text = (o: { wins: number; losses: number }) => `${o.wins}-${o.losses}`
  const tsOf = (l: Line) => (l.fga + l.fta ? l.pts / (2 * (l.fga + 0.44 * l.fta)) : 0)

  function standings() {
    const rows = teamIds.map(id => {
      const list = seasonGames(id), rec = record(list, id)
      let run = 0
      while (run < list.length && won(list[run], id) === won(list[0], id)) run++
      const off = mean(list.map(g => mine(g, id)[0])), def = mean(list.map(g => mine(g, id)[1]))
      return {
        team: team(id), conference: TEAM_INFO[id].conference, ...rec, winPct: round(rec.wins / Math.max(1, list.length), 3), confRank: 0, divRank: 0,
        homeRecord: text(record(list.filter(g => g.home === id), id)), awayRecord: text(record(list.filter(g => g.away === id), id)),
        last10: text(record(list.slice(0, 10), id)), streak: list.length ? `${won(list[0], id) ? "W" : "L"} ${run}` : "",
        offRating: round(off), defRating: round(def), netRating: round(off - def), pace: 99.4,
        // Proposed additions
        lastSeven: list.slice(0, 7).reverse().map(g => (won(g, id) ? "W" : "L")),
        through: newest[0].date, updatedAt: now.toISOString(),
      }
    }).sort((a, b) => b.wins / (b.wins + b.losses) - a.wins / (a.wins + a.losses) || b.netRating - a.netRating)
    for (const c of ["East", "West"]) rows.filter(r => r.conference === c).forEach((r, i) => { r.confRank = i + 1; r.divRank = Math.floor(i / 3) + 1 })
    return rows
  }
  const table = standings()

  const gameDto = (g: SimGame) => ({ id: g.id, date: g.date + "T00:00:00", status: "Final", homeTeamId: g.home, visitorTeamId: g.away, homeScore: g.hs, visitorScore: g.as, arena: `${TEAM_INFO[g.home].city} Arena` })
  const statRow = (l: Line) => { const p = player.get(l.playerId)!; return { playerId: p.id, playerName: p.name, position: p.pos, jerseyNumber: p.num, minutes: l.min, points: l.pts, rebounds: l.reb, assists: l.ast, steals: l.stl, blocks: l.blk, turnovers: l.tov, fieldGoalPct: round(l.fgm / Math.max(1, l.fga), 3), threePointPct: round(l.tpm / Math.max(1, l.tpa), 3), freeThrowPct: round(l.ftm / Math.max(1, l.fta), 3), plusMinus: 0 } }
  // Proposed box lines add the makes and attempts the database already stores.
  const boxRow = (margin: number) => (l: Line) => ({ ...statRow(l), plusMinus: Math.round((margin * l.min) / 48), fieldGoalsMade: l.fgm, fieldGoalsAttempted: l.fga, threePointersMade: l.tpm, threePointersAttempted: l.tpa, freeThrowsMade: l.ftm, freeThrowsAttempted: l.fta })
  // The game under way: part of each player's last box score, so every total still reconciles.
  const under = [league.tonight[0], league.tonight[1]].map(id => {
    const g = newest.find(x => x.box && has(x, id))!
    return g.box![g.home === id ? 0 : 1].map((l): Line => {
      const cut = (v: number) => Math.floor(v * 0.86), ftm = cut(l.ftm), tpm = cut(l.tpm), two = cut(l.fgm - l.tpm)
      return { ...l, min: round(l.min * 0.82), ftm, fta: Math.max(ftm, cut(l.fta)), tpm, tpa: Math.max(tpm, cut(l.tpa)), fgm: two + tpm, fga: Math.max(two + tpm, cut(l.fga)), pts: two * 2 + tpm * 3 + ftm, reb: cut(l.reb), ast: cut(l.ast), stl: cut(l.stl), blk: cut(l.blk), tov: cut(l.tov) }
    })
  })
  const underScore = under.map(side => side.reduce((s, l) => s + l.pts, 0))
  const underPeriods = underScore.map((total, i) => { const q = i ? [0.3, 0.26, 0.31] : [0.25, 0.33, 0.27], first = q.map(x => Math.round(total * x)); return [...first, total - first.reduce((s, v) => s + v, 0)] })
  const rowsFor = (id: number, from = 0, to = 9999) => newest.filter(g => g.box && g.season >= from && g.season <= to).flatMap(g => g.box!.flatMap((side, k) => side.filter(l => l.playerId === id).map(l => ({ g, l, team: k ? g.away : g.home }))))

  const TIPS = ["23:00", "23:00", "23:30", "00:00", "00:30", "02:00", ""]
  function upcoming(state: Scenario) {
    return TIPS.map((tip, i) => {
      const [home, away] = [league.tonight[i * 2], league.tonight[i * 2 + 1]]
      const midnight = `${today}T05:00:00.0000000Z`
      const at = tip ? `${tip < "12" ? addDays(today, 1) : today}T${tip}:00.0000000Z` : null
      const live = i === 0 && (state === "stale" || state === "live" || state === "current"), over = i === 1 && state === "current", off = i === 5
      const score = live ? underScore : over ? [104, 111] : [0, 0]
      const base = { id: `00299${i + 10001}`, homeTeamId: home, visitorTeamId: away, homeScore: score[0], visitorScore: score[1], arena: `${TEAM_INFO[home].city} Arena` }
      const game = state === "current"
        // What the API sends today: no tip time once a game starts, and TBD or postponed read as "In Progress" at 0-0.
        ? { ...base, date: live || over || off || !at ? midnight : at, status: over ? "Final" : live || off || !at ? "In Progress" : "Scheduled" }
        // Proposed: `tipoff` is null when none is published, postponements and neutral sites are stated.
        : { ...base, date: at ?? midnight, tipoff: at, status: off ? "Postponed" : live ? "In Progress" : "Scheduled", neutralSite: i === 3, ...(i === 3 && { arena: "Neutral Site Arena" }) }
      return { game, homeTeam: team(home), visitorTeam: team(away) }
    })
  }

  function averages(id: number, unboxed: boolean, before?: SimGame) {
    const list = before ? seasonGames(id, before.season).filter(g => g.date < before.date) : seasonGames(id)
    const side = (g: SimGame, k: "reb" | "ast") => g.box![g.home === id ? 0 : 1].reduce((s, l) => s + l[k], 0)
    const box = unboxed ? [] : list
    const perBox = (k: "reb" | "ast") => (box.length ? round(mean(box.map(g => side(g, k)))) : null)
    return { teamId: id, gamesPlayed: list.length, boxScoreGames: box.length, ...record(list, id), points: round(mean(list.map(g => mine(g, id)[0]))), allowed: round(mean(list.map(g => mine(g, id)[1]))), rebounds: perBox("reb"), assists: perBox("ast"), through: list[0]?.date ?? null, lastPlayed: list[0]?.date ?? null }
  }

  function history(q: URLSearchParams, state: Scenario) {
    const id = Number(q.get("teamId")) || null, from = +(q.get("fromSeason") ?? 1996), to = +(q.get("toSeason") ?? 2025)
    // `partial` leaves one whole season out of the archive.
    const list = games.filter(g => g.season >= from && g.season <= to && (!id || has(g, id)) && !(state === "partial" && g.season === current - 2))
    const years = [...new Set(list.map(g => g.season))]
    const margin = (g: SimGame) => Math.abs(g.hs - g.as)
    const dto = (g: SimGame) => ({ id: g.id, date: g.date, seasonYear: g.season, month: +g.date.slice(5, 7), homeTeamId: g.home, awayTeamId: g.away, homeScore: g.hs, awayScore: g.as })
    const wins = (l: SimGame[]) => l.filter(g => (id ? won(g, id) : g.hs > g.as)).length
    // Proposed: months outside October to April that hold games. `current` leaves them out, as the API does.
    const months = [10, 11, 12, 1, 2, 3, 4, ...(state === "current" ? [] : [5, 6, 7, 8, 9].filter(m => list.some(g => +g.date.slice(5, 7) === m)))], placement = id && from === to
    const ranked = placement ? teamIds.map(t => ({ t, ...record(games.filter(g => g.season === from && has(g, t)), t) })).filter(x => x.wins + x.losses).sort((a, b) => b.wins / (b.wins + b.losses) - a.wins / (a.wins + a.losses)) : []
    const conf: Record<string, number> = {}
    const teams = ranked.map((x, i) => { const c = TEAM_INFO[x.t].conference; conf[c] = (conf[c] ?? 0) + 1; return { teamId: x.t, teamName: TEAM_INFO[x.t].fullName, abbreviation: TEAM_INFO[x.t].abbreviation, conference: c, wins: x.wins, losses: x.losses, gameCount: x.wins + x.losses, winPct: round(x.wins / (x.wins + x.losses), 3), leagueRank: i + 1, conferenceRank: conf[c] } })
    const self = teams.find(t => t.teamId === id)
    const byMargin = [...list].sort((a, b) => margin(a) - margin(b) || b.date.localeCompare(a.date))
    const pick = (l: SimGame[], f: (g: SimGame) => number) => (l.length ? dto(l.reduce((a, b) => (f(b) > f(a) ? b : a))) : null)
    return {
      metrics: { totalGames: list.length, seasonsCovered: years.length, avgMarginOfVictory: round(mean(list.map(margin))) },
      seasonBarData: Array.from({ length: to - from + 1 }, (_, i) => ({ seasonYear: from + i, seasonLabel: label(from + i), gameCount: list.filter(g => g.season === from + i).length, annotation: { 1998: "lockout", 2011: "lockout", 2019: "bubble" }[from + i] ?? null })),
      heatmapData: years.flatMap(y => months.map(m => { const c = list.filter(g => g.season === y && +g.date.slice(5, 7) === m), w = wins(c); return { seasonYear: y, month: m, wins: w, losses: c.length - w, winPct: c.length ? round(w / c.length, 3) : null } })),
      closestGames: byMargin.slice(0, 20).map(dto),
      blowoutGames: [...byMargin].reverse().filter(g => margin(g) >= 20).slice(0, 20).map(dto),
      seasonStats: years.map(y => { const s = list.filter(g => g.season === y), w = wins(s); return { seasonYear: y, seasonLabel: label(y), gameCount: s.length, winPct: id ? round(w / s.length, 3) : null, homeWinPct: id && w ? round(s.filter(g => g.home === id && won(g, id)).length / w, 3) : null, awayWinPct: id && w ? round(s.filter(g => g.away === id && won(g, id)).length / w, 3) : null, avgTotalPoints: id ? null : round(mean(s.map(g => g.hs + g.as))), leagueHomeWinPct: id ? null : round(w / s.length, 3), closeGames: s.filter(g => margin(g) <= 5).length, moderateGames: s.filter(g => margin(g) > 5 && margin(g) < 20).length, blowoutGames: s.filter(g => margin(g) >= 20).length } }),
      bestWorstGames: id ? { largestWin: pick(list.filter(g => won(g, id)), margin), largestLoss: pick(list.filter(g => !won(g, id)), margin), highestScoringGame: pick(list, g => g.hs + g.as), lowestScoringGame: pick(list, g => -g.hs - g.as) } : null,
      leaguePlacement: self ? { seasonYear: from, seasonLabel: label(from), selectedTeamId: id, selectedLeagueRank: self.leagueRank, selectedConferenceRank: self.conferenceRank, selectedConference: self.conference, teams } : null,
    }
  }

  function playerHistory(q: URLSearchParams) {
    const p = player.get(Number(q.get("playerId")))
    if (!p) return null
    const all = rowsFor(p.id), years = [...new Set(all.map(x => x.g.season))].sort()
    const rows = rowsFor(p.id, +(q.get("fromSeason") ?? 1996), +(q.get("toSeason") ?? 2025))
    const adv = (l: Line) => ({ offRating: 112.4, defRating: 109.1, netRating: round(3.3 + (l.pts - p.ppg) / 2), astPct: round(l.ast / 30, 3), orebPct: 0.04, drebPct: 0.12, rebPct: round(l.reb / 70, 3), efgPct: round((l.fgm + 0.5 * l.tpm) / Math.max(1, l.fga), 3), tsPct: round(tsOf(l), 3), usgPct: round(Math.min(0.4, 0.1 + l.fga / 90), 3), pace: 99.2, pie: round(l.pts / 220, 3) })
    const full = rows.map(({ g, l, team: t }) => ({
      gameId: g.id, date: g.date, seasonYear: g.season, teamId: t, opponentTeamId: g.home === t ? g.away : g.home, isHome: g.home === t, won: won(g, t), homeTeamId: g.home, awayTeamId: g.away, homeScore: g.hs, awayScore: g.as, startPosition: p.ppg > 12 ? p.pos[0] : "",
      minutes: l.min, points: l.pts, rebounds: l.reb, assists: l.ast, steals: l.stl, blocks: l.blk, turnovers: l.tov, personalFouls: l.pf, plusMinus: won(g, t) ? 6 : -5, fieldGoalsMade: l.fgm, fieldGoalsAttempted: l.fga, fieldGoalPct: round(l.fgm / Math.max(1, l.fga), 3), threePointersMade: l.tpm, threePointersAttempted: l.tpa, threePointPct: round(l.tpm / Math.max(1, l.tpa), 3), freeThrowsMade: l.ftm, freeThrowsAttempted: l.fta, freeThrowPct: round(l.ftm / Math.max(1, l.fta), 3), offensiveRebounds: l.oreb, defensiveRebounds: l.reb - l.oreb, ...adv(l),
    }))
    type Full = (typeof full)[number]
    const avg = (list: Full[]) => {
      const m = (k: keyof Full, d = 1) => round(mean(list.map(x => Number(x[k]))), d), s = (k: keyof Full) => list.reduce((a, x) => a + Number(x[k]), 0), ratio = (a: keyof Full, b: keyof Full) => round(s(a) / Math.max(1, s(b)), 3)
      return { gamesPlayed: list.length, minutes: m("minutes"), points: m("points"), rebounds: m("rebounds"), assists: m("assists"), steals: m("steals"), blocks: m("blocks"), turnovers: m("turnovers"), plusMinus: m("plusMinus"), fieldGoalPct: ratio("fieldGoalsMade", "fieldGoalsAttempted"), threePointPct: ratio("threePointersMade", "threePointersAttempted"), freeThrowPct: ratio("freeThrowsMade", "freeThrowsAttempted"), efgPct: m("efgPct", 3), tsPct: m("tsPct", 3), netRating: m("netRating"), usgPct: m("usgPct", 3), astPct: m("astPct", 3), rebPct: m("rebPct", 3), pie: m("pie", 3) }
    }
    const best = (f: (x: Full) => number) => (full.length ? full.reduce((a, b) => (f(b) > f(a) ? b : a)) : null)
    const split = (key: string, l: string, f: (x: Full) => boolean) => ({ key, label: l, ...avg(full.filter(f)) })
    return {
      player: { playerId: p.id, playerName: p.name, position: p.pos, jerseyNumber: p.num, isActive: true, currentTeamId: p.team, currentTeamName: TEAM_INFO[p.team].fullName, currentTeamAbbreviation: TEAM_INFO[p.team].abbreviation, firstSeasonYear: years[0], lastSeasonYear: years[years.length - 1] },
      availableSeasonYears: years, metrics: (({ gamesPlayed, minutes, points, rebounds, assists }) => ({ totalGames: gamesPlayed, seasonsCovered: new Set(full.map(x => x.seasonYear)).size, avgMinutes: minutes, avgPoints: points, avgRebounds: rebounds, avgAssists: assists }))(avg(full)),
      gameLog: full, seasonStats: years.filter(y => full.some(x => x.seasonYear === y)).map(y => ({ seasonYear: y, seasonLabel: label(y), ...avg(full.filter(x => x.seasonYear === y)) })),
      homeAwaySplits: [split("home", "Home", x => x.isHome), split("away", "Away", x => !x.isHome)], winLossSplits: [split("wins", "Wins", x => x.won), split("losses", "Losses", x => !x.won)],
      highlights: { highestPoints: best(x => x.points), highestRebounds: best(x => x.rebounds), highestAssists: best(x => x.assists), bestEfficiency: best(x => x.tsPct), worstShooting: best(x => (x.fieldGoalsAttempted ? -x.fieldGoalPct : -9)), bestPlusMinus: best(x => x.plusMinus), worstPlusMinus: best(x => -x.plusMinus) },
    }
  }

  type Window = number | "season"
  const windowOf = (q: URLSearchParams): Window => (q.get("window") === "season" ? "season" : q.get("window") === "10" ? 10 : 5)
  function form(window: Window) {
    return players.flatMap(p => {
      const rows = rowsFor(p.id, current, current), season = window === "season"
      const a = season ? rows : rows.slice(0, window), b = season ? rowsFor(p.id, current - 1, current - 1) : rows.slice(window)
      if (Math.min(a.length, b.length) < (season ? 10 : window)) return []
      const m = (l: typeof rows, f: (l: Line) => number, d = 1) => round(mean(l.map(x => f(x.l))), d)
      const pair = (f: (l: Line) => number, d = 1) => [m(a, f, d), m(b, f, d), round(mean(a.map(x => f(x.l))) - mean(b.map(x => f(x.l))), d)]
      const [pts, reb, ast, fg, ts] = [pair(l => l.pts), pair(l => l.reb), pair(l => l.ast), pair(l => l.fgm / Math.max(1, l.fga), 3), pair(tsOf, 3)]
      return [{ playerId: p.id, playerName: p.name, position: p.pos, jerseyNumber: p.num, team: team(p.team), heatScore: round(pts[2] * 0.3 + ts[2] * 5 + ast[2] * 0.1 + reb[2] * 0.08, 3), gamesPlayed: a.length, baselineGamesPlayed: b.length, ptsAvg: pts[0], rebAvg: reb[0], astAvg: ast[0], fgPct: fg[0], tsPct: ts[0], netRating: 2.1, baselinePtsAvg: pts[1], baselineRebAvg: reb[1], baselineAstAvg: ast[1], baselineFgPct: fg[1], baselineTsPct: ts[1], baselineNetRating: 1.4, ptsDelta: pts[2], rebDelta: reb[2], astDelta: ast[2], fgPctDelta: fg[2], tsPctDelta: ts[2], netRatingDelta: 0.7 }]
    })
  }
  function teamForm(window: Window) {
    return teamIds.flatMap(id => {
      const l = seasonGames(id), season = window === "season", a = season ? l : l.slice(0, window), b = season ? seasonGames(id, current - 1) : l.slice(window)
      if (b.length < (season ? 1 : window)) return []
      const s = (x: SimGame[]) => { const w = record(x, id), o = mean(x.map(g => mine(g, id)[0])), d = mean(x.map(g => mine(g, id)[1])); return { ...w, pct: w.wins / x.length, o, d, n: o - d } }
      const x = s(a), y = s(b)
      return [{ team: team(id), heatScore: round((x.pct - y.pct) * 6 + (x.n - y.n) * 0.15 + (x.o - y.o) * 0.05 + (y.d - x.d) * 0.05, 3), windowWins: x.wins, windowLosses: x.losses, windowWinPct: round(x.pct, 3), windowPtsScored: round(x.o), windowPtsAllowed: round(x.d), windowNetRating: round(x.n), baselineWinPct: round(y.pct, 3), baselineOffRating: round(y.o), baselineDefRating: round(y.d), baselineNetRating: round(y.n), winPctDelta: round(x.pct - y.pct, 3), scoringDelta: round(x.o - y.o), netRatingDelta: round(x.n - y.n) }]
    })
  }

  // ── Proposed contracts ─────────────────────────────────────────────
  const result = (g: SimGame) => ({ id: g.id, gameDate: g.date, status: "Final", homeTeamId: g.home, visitorTeamId: g.away, homeScore: g.hs, visitorScore: g.as, overtimes: g.hp.length - 4 })
  const lastDay = newest[0].date
  function gameCenter(id: string, state: Scenario): GameDetail | null {
    const g = games.find(x => x.id === id)
    if (g) {
      const [home, away] = (g.box ?? [[], []]).map((side, k) => side.map(boxRow(k ? g.as - g.hs : g.hs - g.as)))
      return {
        id, gameDate: g.date, status: "Final", tipoff: null, arena: `${TEAM_INFO[g.home].city} Arena`, neutralSite: false,
        homeTeamId: g.home, visitorTeamId: g.away, homeScore: g.hs, visitorScore: g.as, period: g.hp.length, clock: "0:00",
        // `delayed` sends a final whose box score and quarters have not fully arrived.
        homePeriods: g.hp, visitorPeriods: state === "delayed" ? g.ap.slice(0, 3) : g.ap,
        homePlayers: state === "delayed" ? home.slice(2) : home, visitorPlayers: away,
        pregame: g.box ? [averages(g.away, state === "unboxed", g), averages(g.home, false, g)] : null, updatedAt: now.toISOString(),
      }
    }
    const u = upcoming(state).find(x => x.game.id === id)?.game
    if (!u) return null
    const live = u.status === "In Progress"
    return {
      id, gameDate: today, status: u.status as GameDetail["status"], tipoff: "tipoff" in u ? u.tipoff : null, arena: u.arena, neutralSite: "neutralSite" in u && u.neutralSite,
      homeTeamId: u.homeTeamId, visitorTeamId: u.visitorTeamId, homeScore: live ? u.homeScore : null, visitorScore: live ? u.visitorScore : null,
      period: live ? 4 : null, clock: live ? "7:38" : null, homePeriods: live ? underPeriods[0] : [], visitorPeriods: live ? underPeriods[1] : [],
      homePlayers: live ? under[0].map(boxRow(underScore[0] - underScore[1])) : [], visitorPlayers: live ? under[1].map(boxRow(underScore[1] - underScore[0])) : [],
      pregame: live ? [averages(u.visitorTeamId, false), averages(u.homeTeamId, false)] : null, updatedAt: new Date(Date.now() - (state === "stale" ? 26 : 1) * 6e4).toISOString(),
    }
  }
  const editionInput = { league, table, form, result, lastDay, chicago: zoneDate("America/Chicago", now), box: (id: string) => games.find(g => g.id === id)! }

  return function route(url: URL, state: Scenario): unknown {
    const p = url.pathname, q = url.searchParams
    let m: RegExpMatchArray | null
    // One game with a credit and nothing else in the league.
    if (state === "sourced") return p === `/api/games/${SOURCED.id}` ? SOURCED : /matchup/.test(p) ? { team: team(SOURCED.homeTeamId), opponent: team(SOURCED.visitorTeamId), games: [], teamWins: 0, opponentWins: 0 } : null
    if (p === "/api/games/upcoming") return state === "empty" ? [] : upcoming(state)
    if (p === "/api/players/season-averages") {
      const ids = (q.get("teamIds") ?? "").split(",").map(Number)
      return Object.fromEntries(players.filter(x => ids.includes(x.team)).map(x => { const l = rowsFor(x.id, current, current).map(y => y.l), a = (f: (l: Line) => number, d = 1) => round(mean(l.map(f)), d); return [x.id, { playerId: x.id, playerName: x.name, position: x.pos, jerseyNumber: x.num, gamesPlayed: l.length, ptsAvg: a(y => y.pts), rebAvg: a(y => y.reb), astAvg: a(y => y.ast), stlAvg: a(y => y.stl), blkAvg: a(y => y.blk), fgPct: a(y => y.fgm / Math.max(1, y.fga), 3), fg3Pct: 0.36, tsPct: a(tsOf, 3) }] }))
    }
    if (p === "/api/players/search") {
      const s = (q.get("query") ?? "").trim().toLowerCase() // accent sensitive, like the current endpoint
      return state === "empty" || !s ? [] : players.filter(x => x.name.toLowerCase().includes(s)).slice(0, 20).map(x => { const y = rowsFor(x.id); return { playerId: x.id, playerName: x.name, position: x.pos, jerseyNumber: x.num, currentTeamId: x.team, currentTeamName: TEAM_INFO[x.team].fullName, currentTeamAbbreviation: TEAM_INFO[x.team].abbreviation, isActive: true, firstSeasonYear: Math.min(...y.map(z => z.g.season)), lastSeasonYear: Math.max(...y.map(z => z.g.season)), gamesPlayed: y.length } })
    }
    if (p === "/api/players/history") { const h = playerHistory(q); return h && state === "empty" ? { ...h, metrics: { ...h.metrics, totalGames: 0, seasonsCovered: 0 }, gameLog: [], seasonStats: [] }
      // Short records: the last digit of an odd player id is the number of appearances.
      : h && state === "partial" && h.player.playerId % 2 ? { ...h, gameLog: h.gameLog.slice(0, h.player.playerId % 10) } : h }
    if (p === "/api/history") return state === "empty" ? { metrics: { totalGames: 0, seasonsCovered: 0, avgMarginOfVictory: 0 }, seasonBarData: [], heatmapData: [], closestGames: [], blowoutGames: [], seasonStats: [], bestWorstGames: null, leaguePlacement: null } : history(q, state)
    if (p === "/api/standings") return state === "empty" ? [] : state === "current" ? table.map(({ lastSeven, through, updatedAt, ...row }) => row)
      : state === "partial" ? table.filter((_, i) => i !== 11 && i !== 20)
      : state === "stale" ? table.map(row => ({ ...row, updatedAt: new Date(now.getTime() - 3 * 864e5).toISOString() })) : table
    if (p === "/api/hot/players") { const l = form(windowOf(q)).map(({ baselineGamesPlayed, ...x }) => x).sort((a, b) => b.heatScore - a.heatScore); return state === "empty" ? { hot: [], cold: [] } : { hot: l.filter(x => x.heatScore > 0).slice(0, 25), cold: l.filter(x => x.heatScore < 0).reverse().slice(0, 25) } }
    if (p === "/api/hot/teams") { const l = teamForm(windowOf(q)).sort((a, b) => b.heatScore - a.heatScore); return state === "empty" ? { hot: [], cold: [] } : { hot: l.slice(0, 15), cold: l.slice(15).reverse() } }
    if ((m = p.match(/^\/api\/teams\/(\d+)\/matchup\/(\d+)$/))) {
      const [a, b] = [+m[1], +m[2]], l = newest.filter(g => g.box && has(g, a) && has(g, b)).slice(0, 5), w = l.filter(g => won(g, a)).length
      return { team: team(a), opponent: team(b), games: state === "empty" ? [] : l.map(g => ({ game: gameDto(g), homeTeam: team(g.home), visitorTeam: team(g.away), homePlayerStats: g.box![0].map(statRow), visitorPlayerStats: g.box![1].map(statRow) })), teamWins: state === "empty" ? 0 : w, opponentWins: state === "empty" ? 0 : l.length - w }
    }
    // Proposed
    if (p === "/api/games/results") { const date = q.get("date") ?? lastDay, l = games.filter(g => g.date === date); return { gameDate: date, coverage: state === "partial" ? "partial" : "complete", expected: state === "empty" ? 0 : l.length, updatedAt: now.toISOString(), games: state === "empty" ? [] : (state === "partial" ? l.slice(0, -2) : l).map(result) } }
    if ((m = p.match(/^\/api\/teams\/(\d+)\/recent$/))) { const id = +m[1]; return { teamId: id, seasonYear: current, games: state === "empty" ? [] : seasonGames(id).slice(0, Number(q.get("limit") ?? 9)).map(result) } }
    if (p === "/api/teams/season-averages") return (q.get("teamIds") ?? "").split(",").map(Number).filter(id => TEAM_INFO[id]).map((id, i) => averages(id, state === "unboxed" && i % 2 === 0))
    if (p === "/api/hot/scoring") { const window = windowOf(q), l = state === "empty" ? [] : form(window); return { window, through: lastDay, eligible: l.length, players: l.filter(x => x.ptsDelta > 0).sort((a, b) => b.ptsDelta - a.ptsDelta).slice(0, 5) } }
    if (p === "/api/daily") return editionCalendar(editionInput)
    if ((m = p.match(/^\/api\/daily\/(\d{4}-\d\d-\d\d)$/))) return editionFor(editionInput, m[1], state, q.get("revision"))
    if ((m = p.match(/^\/api\/games\/(\d{10})$/))) return gameCenter(m[1], state)
    return null
  }
}

export function fixtureServer(): Plugin {
  let state: Scenario = "ok"
  return {
    name: "netball-fixtures",
    configureServer: serve,
    configurePreviewServer: serve,
  }

  function serve(server: Pick<PreviewServer, "middlewares">) {
      let api: ReturnType<typeof createApi> | undefined
      server.middlewares.use((req: IncomingMessage, res: ServerResponse, next: () => void) => {
        const url = new URL(req.url ?? "/", "http://localhost")
        const send = (code: number, body: unknown) => { res.statusCode = code; res.setHeader("content-type", "application/json"); res.end(JSON.stringify(body)) }
        // Switch scenarios from a terminal or test: /__fixtures?state=error
        if (url.pathname === "/__fixtures") { state = (url.searchParams.get("state") as Scenario) ?? "ok"; return send(200, { state }) }
        if (!url.pathname.startsWith("/api/")) return next()
        const reply = () => {
          if (state === "error") return send(500, { error: "Fixture failure" })
          const body = (api ??= createApi())(url, state)
          return body === null ? send(404, { error: "Not found" }) : send(200, body)
        }
        if (state === "slow") setTimeout(reply, 4000)
        else reply()
      })
  }
}
