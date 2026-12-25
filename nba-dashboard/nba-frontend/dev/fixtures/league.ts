// A fictional league for local design work. Real team names, invented players and results.
// Everything downstream (standings, averages, streaks, line scores) is derived from the
// same simulated games so totals always reconcile. Never imported by the application.
import { TEAM_INFO } from "../../src/data/teams"
import { identityIn } from "../../src/lib/franchise"

export type Line = {
  playerId: number; min: number; pts: number; reb: number; oreb: number; ast: number; stl: number; blk: number
  tov: number; pf: number; fgm: number; fga: number; tpm: number; tpa: number; ftm: number; fta: number
}
export type SimGame = {
  id: string; season: number; date: string; home: number; away: number
  hs: number; as: number; hp: number[]; ap: number[]; box: Line[][] | null
}
export type SimPlayer = { id: number; name: string; team: number; pos: string; num: string; ppg: number; rpg: number; apg: number; bpg: number; from: number }

export const teamIds = Object.keys(TEAM_INFO).map(Number)
export const FIRST_SEASON = 1996
export const BOX_FROM = 2024

function rng(seed: number) {
  return () => {
    seed = (seed + 0x6d2b79f5) | 0
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed)
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}
const iso = (d: Date) => d.toISOString().slice(0, 10)
export const addDays = (day: string, n: number) => iso(new Date(Date.parse(day) + n * 864e5))
export const zoneDate = (zone: string, now = new Date()) => new Intl.DateTimeFormat("sv-SE", { timeZone: zone }).format(now)
export const seasonOf = (day: string) => +day.slice(0, 4) - (+day.slice(5, 7) >= 10 ? 0 : 1)

const FIRST = "Sam Alex Jalen Marcus Théo Nikola Andre Devin Kofi Mateo Isaiah Luka Darius Jonas Malik Owen Tariq Emil Rashad Goran Caleb Terrence Bruno Elijah Viktor Amari Dante Felix Quincy Xavier".split(" ")
const LAST = "Rivers Lake Okafor Whitlock Đurović Bellamy Castellano Fontaine Hargrove Ibáñez Jokanović Kessington Lindqvist Marchetti Nwosu Oyelaran Pemberton Quarles Rasmussen Šimunović Thibodeau Underhill Vasquez Winslow Yarborough Zieliński Ashdown Brightwater Coleridge Featherstone-Okonkwo".split(" ")
const POS = ["Guard", "Guard", "Forward", "Forward", "Center", "Guard", "Forward", "Center", "Guard-Forward", "Forward-Center"]

export function buildLeague(now = new Date()) {
  const today = zoneDate("America/New_York", now)
  const current = seasonOf(today)
  const r = rng(2026)
  const normal = () => (r() + r() + r() + r() - 2) * 1.73

  const players: SimPlayer[] = []
  teamIds.forEach((team, t) => POS.forEach((pos, i) => {
    const n = players.length
    const star = [22, 17, 15, 12, 10, 8, 7, 6, 4, 3][i] + r() * (i ? 4 : 9)
    const big = pos.includes("Center"), guard = pos.startsWith("Guard")
    players.push({
      id: 9000001 + n, name: `${FIRST[n % 30]} ${LAST[(n * 7 + Math.floor(n / 30)) % 30]}`, team, pos,
      num: i === 7 ? "" : String((n * 13 + i) % 56), ppg: star, rpg: (big ? 8 : guard ? 3 : 5) * (0.6 + r() * 0.7) * (i < 5 ? 1 : 0.6),
      apg: (guard ? 5.5 : 2) * (0.5 + r() * 0.8) * (i < 5 ? 1 : 0.6), bpg: big ? 1.4 : 0.4, from: i === 7 ? current : i === 8 ? BOX_FROM + 1 : BOX_FROM,
    })
  }))
  const byTeam = new Map(teamIds.map(id => [id, players.filter(p => p.team === id)]))
  // Two players surge and two slump over the last week so form views have real shapes.
  const surge = new Map([[players[63].id, 1.4], [players[171].id, 1.35], [players[10].id, 0.6], [players[200].id, 0.55]])

  function line(p: SimPlayer, boost: number): Line {
    const goal = Math.max(0, p.ppg * boost + normal() * (p.ppg * 0.15 + 0.7))
    const tpm = Math.round(goal * (p.pos === "Center" ? 0.05 : 0.13)), ftm = Math.round(goal * 0.18 * (0.5 + r()))
    const two = Math.max(0, Math.round((goal - tpm * 3 - ftm) / 2)), fgm = two + tpm
    const reb = Math.max(0, Math.round(p.rpg + normal() * 2.2))
    return {
      playerId: p.id, min: Math.max(4, Math.min(44, Math.round((p.ppg * 1.05 + 11 + normal() * 3) * 10) / 10)), pts: two * 2 + tpm * 3 + ftm,
      reb, oreb: Math.round(reb * 0.25), ast: Math.max(0, Math.round(p.apg + normal() * 1.8)), stl: Math.floor(r() * 2.6), blk: Math.max(0, Math.round(p.bpg + normal() * 0.8)),
      tov: Math.floor(r() * 4), pf: Math.floor(r() * 5), fgm, fga: fgm + Math.round(goal * 0.42 * (0.7 + r() * 0.6)), tpm, tpa: tpm + Math.round(r() * 5), ftm, fta: ftm + Math.floor(r() * 2),
    }
  }
  function split(total: number, n: number) {
    const cut = Array.from({ length: n }, () => 1 + normal() * 0.13), s = cut.reduce((a, b) => a + b, 0)
    const out = cut.map(c => Math.round(total * c / s))
    out[n - 1] += total - out.reduce((a, b) => a + b, 0)
    return out
  }

  const games: SimGame[] = []
  function season(year: number) {
    const target = year === 1998 ? 50 : year === 2011 ? 66 : year === 2020 ? 72 : 82
    let day = year === 1998 ? "1999-02-05" : year === 2011 ? "2011-12-25" : year === 2020 ? "2020-12-22" : `${year}-10-21`
    const strength = new Map(teamIds.map(id => [id, normal() * 4.5]))
    const gp = new Map(teamIds.map(id => [id, 0]))
    for (let i = 0, seq = 1; i < 320 && day < today; i++, day = addDays(day, 1)) {
      if (year === 2019 && day === "2020-03-12") day = "2020-07-30"
      if (day.slice(5) === "12-24" || day.slice(5) === "11-26") continue
      const left = teamIds.filter(id => gp.get(id)! < target).map(id => ({ id, k: gp.get(id)! + r() * 2.5 })).sort((a, b) => a.k - b.k)
      const count = Math.min(Math.floor(left.length / 2), 4 + Math.floor(r() * 7)) * 2
      if (count < 2) break
      const slate = left.slice(0, count).sort(() => r() - 0.5).map(x => x.id)
      for (let j = 0; j + 1 < slate.length; j += 2) {
        const [home, away] = [slate[j], slate[j + 1]]
        gp.set(home, gp.get(home)! + 1); gp.set(away, gp.get(away)! + 1)
        const box = year < BOX_FROM ? null : [home, away].map(id => {
          const edge = 1 + (strength.get(id)! + (id === home ? 2.5 : 0)) / 130
          const recent = year === current && Date.parse(today) - Date.parse(day) < 12 * 864e5
          return byTeam.get(id)!.filter((p, k) => p.from <= year && (k === 0 || r() > 0.04)).map(p => line(p, edge * (recent ? surge.get(p.id) ?? 1 : 1)))
        })
        // Bench points for players who predate the simulated rosters keep old totals plausible.
        let [hs, as] = box ? box.map(b => b.reduce((s, l) => s + l.pts, 0)) : [home, away].map((id, k) => Math.round(92 + (year - 1996) * 0.75 + strength.get(id)! + (k ? 0 : 2.5) + normal() * 10))
        if (hs === as) { if (box) { box[0][0].ftm++; box[0][0].fta++; box[0][0].pts++ } hs++ }
        const ot = Math.abs(hs - as) <= 7 && r() < 0.3
        const extra = ot ? 7 + Math.floor(r() * 5) : 0, low = Math.min(hs, as) - extra
        const hp = ot ? [...split(low, 4), hs - low] : split(hs, 4), ap = ot ? [...split(low, 4), as - low] : split(as, 4)
        // Charlotte and New Orleans sat out some seasons. The draws above still run, so nothing else changes.
        if (!identityIn(home, year) || !identityIn(away, year)) continue
        games.push({ id: `002${String(year % 100).padStart(2, "0")}${String(seq++).padStart(5, "0")}`, season: year, date: day, home, away, hs, as, hp, ap, box })
      }
    }
  }
  for (let y = FIRST_SEASON; y <= current; y++) season(y)

  const tonight = teamIds.map(id => ({ id, k: r() })).sort((a, b) => a.k - b.k).slice(0, 14).map(x => x.id)
  return { today, current, players, byTeam, games, tonight }
}
export type League = ReturnType<typeof buildLeague>
