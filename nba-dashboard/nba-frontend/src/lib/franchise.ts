import { TEAM_INFO } from "../data/teams"
import { seasonLabel, seasonYears } from "./season"

export type Identity = { fullName: string; name: string; abbreviation: string }

/** Names a franchise used since 1996–97, with the last season of each. Null means it had no team. */
const FORMER: Partial<Record<number, [through: number, identity: Identity | null][]>> = {
  1610612764: [[1996, { fullName: "Washington Bullets", name: "Bullets", abbreviation: "WSB" }]],
  1610612763: [[2000, { fullName: "Vancouver Grizzlies", name: "Grizzlies", abbreviation: "VAN" }]],
  1610612760: [[2007, { fullName: "Seattle SuperSonics", name: "SuperSonics", abbreviation: "SEA" }]],
  1610612751: [[2011, { fullName: "New Jersey Nets", name: "Nets", abbreviation: "NJN" }]],
  1610612746: [[2014, { fullName: "Los Angeles Clippers", name: "Clippers", abbreviation: "LAC" }]],
  // The league credits the first Charlotte Hornets to today's Charlotte team, not to New Orleans.
  1610612766: [
    [2001, { fullName: "Charlotte Hornets", name: "Hornets", abbreviation: "CHH" }],
    [2003, null],
    [2013, { fullName: "Charlotte Bobcats", name: "Bobcats", abbreviation: "CHA" }],
  ],
  1610612740: [
    [2001, null],
    [2004, { fullName: "New Orleans Hornets", name: "Hornets", abbreviation: "NOH" }],
    [2006, { fullName: "New Orleans/Oklahoma City Hornets", name: "Hornets", abbreviation: "NOK" }],
    [2012, { fullName: "New Orleans Hornets", name: "Hornets", abbreviation: "NOH" }],
  ],
}

/** The team's name in a season. Null when the franchise did not play, or the id is unknown. */
export function identityIn(teamId: number, season: number): Identity | null {
  const former = FORMER[teamId]?.find(([through]) => season <= through)
  return former ? former[1] : TEAM_INFO[teamId] ?? null
}

export type Era = Identity & { from: number; to: number }

/** Each name used in a range of seasons, oldest first. Seasons without a team split an era. */
export function erasIn(teamId: number, from: number, to: number): Era[] {
  const eras: Era[] = []
  for (const year of seasonYears(from, to)) {
    const identity = identityIn(teamId, year), last = eras.at(-1)
    if (!identity) continue
    if (last?.fullName === identity.fullName && last.to === year - 1) last.to = year
    else eras.push({ fullName: identity.fullName, name: identity.name, abbreviation: identity.abbreviation, from: year, to: year })
  }
  return eras
}

export const spanText = (from: number, to: number) => (from === to ? seasonLabel(from) : `${seasonLabel(from)} to ${seasonLabel(to)}`)

/** Which name heads the page, and a sentence for any others in the range. */
export function headingFor(teamId: number, from: number, to: number): { name: string; note: string | null } {
  const now = TEAM_INFO[teamId]?.fullName ?? "This team", eras = erasIn(teamId, from, to)
  const name = eras.at(-1)?.fullName ?? now
  const others = [...new Set(eras.map(era => era.fullName))].filter(other => other !== name)
    .map(other => `the ${other} (${eras.filter(era => era.fullName === other).map(era => spanText(era.from, era.to)).join(", ")})`)
  const parts = [name !== now && !eras.some(era => era.fullName === now) && `Now the ${now}.`, others.length > 0 && `Includes ${others.length > 1 ? `${others.slice(0, -1).join(", ")} and ` : ""}${others[others.length - 1]}.`]
  return { name, note: parts.filter(Boolean).join(" ") || null }
}
