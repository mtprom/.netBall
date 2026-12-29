export interface TeamColorDef {
  primary: string
  secondary: string
}

export const TEAM_COLORS: Record<number, TeamColorDef> = {
  // Eastern Conference
  1610612737: { primary: "#E03A3E", secondary: "#C1D32F" },  // Atlanta Hawks
  1610612738: { primary: "#007A33", secondary: "#BA9653" },  // Boston Celtics
  1610612751: { primary: "#000000", secondary: "#FFFFFF" },  // Brooklyn Nets
  1610612766: { primary: "#1D1160", secondary: "#00788C" },  // Charlotte Hornets
  1610612741: { primary: "#CE1141", secondary: "#000000" },  // Chicago Bulls
  1610612739: { primary: "#860038", secondary: "#FDBB30" },  // Cleveland Cavaliers
  1610612765: { primary: "#C8102E", secondary: "#1D42BA" },  // Detroit Pistons
  1610612754: { primary: "#002D62", secondary: "#FDBB30" },  // Indiana Pacers
  1610612748: { primary: "#98002E", secondary: "#F9A01B" },  // Miami Heat
  1610612749: { primary: "#00471B", secondary: "#EEE1C6" },  // Milwaukee Bucks
  1610612752: { primary: "#006BB6", secondary: "#F58426" },  // New York Knicks
  1610612753: { primary: "#0077C0", secondary: "#C4CED4" },  // Orlando Magic
  1610612755: { primary: "#006BB6", secondary: "#ED174C" },  // Philadelphia 76ers
  1610612761: { primary: "#CE1141", secondary: "#000000" },  // Toronto Raptors
  1610612764: { primary: "#002B5C", secondary: "#E31837" },  // Washington Wizards

  // Western Conference
  1610612742: { primary: "#00538C", secondary: "#B8C4CA" },  // Dallas Mavericks
  1610612743: { primary: "#0E2240", secondary: "#FEC524" },  // Denver Nuggets
  1610612744: { primary: "#1D428A", secondary: "#FFC72C" },  // Golden State Warriors
  1610612745: { primary: "#CE1141", secondary: "#C4CED4" },  // Houston Rockets
  1610612746: { primary: "#C8102E", secondary: "#1D428A" },  // LA Clippers
  1610612747: { primary: "#552583", secondary: "#FDB927" },  // Los Angeles Lakers
  1610612763: { primary: "#5D76A9", secondary: "#12173F" },  // Memphis Grizzlies
  1610612750: { primary: "#0C2340", secondary: "#236192" },  // Minnesota Timberwolves
  1610612740: { primary: "#0C2340", secondary: "#C8102E" },  // New Orleans Pelicans
  1610612760: { primary: "#007AC1", secondary: "#EF3B24" },  // Oklahoma City Thunder
  1610612756: { primary: "#1D1160", secondary: "#E56020" },  // Phoenix Suns
  1610612757: { primary: "#E03A3E", secondary: "#000000" },  // Portland Trail Blazers
  1610612758: { primary: "#5A2D81", secondary: "#63727A" },  // Sacramento Kings
  1610612759: { primary: "#C4CED4", secondary: "#000000" },  // San Antonio Spurs
  1610612762: { primary: "#002B5C", secondary: "#F9A01B" },  // Utah Jazz
}

export function getTeamColors(teamId: number): { primary: string; secondary: string } {
  const colors = TEAM_COLORS[teamId] ?? { primary: "#6b7280", secondary: "#9ca3af" }
  return { primary: colors.primary, secondary: colors.secondary }
}

function relativeLuminance(hex: string): number {
  const r = parseInt(hex.slice(1, 3), 16) / 255
  const g = parseInt(hex.slice(3, 5), 16) / 255
  const b = parseInt(hex.slice(5, 7), 16) / 255
  const toLinear = (c: number) =>
    c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4
  return 0.2126 * toLinear(r) + 0.7152 * toLinear(g) + 0.0722 * toLinear(b)
}

export function contrast(a: string, b: string): number {
  const [light, dark] = [relativeLuminance(a), relativeLuminance(b)].sort((x, y) => y - x)
  return (light + 0.05) / (dark + 0.05)
}

export const PAPER = "#faf7ef"
export const INK = "#201e19"

function darken(hex: string, amount: number): string {
  const channel = (at: number) => Math.round(parseInt(hex.slice(at, at + 2), 16) * (1 - amount)).toString(16).padStart(2, "0")
  return `#${channel(1)}${channel(3)}${channel(5)}`
}

/** A team color that stays legible as text or a chart line on paper. */
export function getTeamInk(teamId: number): string {
  const { primary, secondary } = getTeamColors(teamId)
  if (contrast(primary, PAPER) < 3 && contrast(secondary, PAPER) >= 4.5) return secondary
  for (let amount = 0; amount < 1; amount += 0.05) {
    const color = darken(primary, amount)
    if (contrast(color, PAPER) >= 4.5) return color
  }
  return INK
}

/** Fill, linework and lettering for team artwork. Light primaries such as silver use dark type. */
export function getTeamTone(teamId: number): { ground: string; detail: string; text: string } {
  const { primary, secondary } = getTeamColors(teamId)
  const text = contrast(primary, PAPER) >= 4.5 ? PAPER : INK
  return { ground: primary, detail: contrast(primary, secondary) >= 1.8 ? secondary : text, text }
}

type TeamInfo = { name: string; fullName: string; abbreviation: string; city: string; conference: string; division: string }

const INFO: Record<string, TeamInfo> = {
  1610612737: { name: "Hawks", fullName: "Atlanta Hawks", abbreviation: "ATL", city: "Atlanta", conference: "East", division: "Southeast" },
  1610612738: { name: "Celtics", fullName: "Boston Celtics", abbreviation: "BOS", city: "Boston", conference: "East", division: "Atlantic" },
  1610612751: { name: "Nets", fullName: "Brooklyn Nets", abbreviation: "BKN", city: "Brooklyn", conference: "East", division: "Atlantic" },
  1610612766: { name: "Hornets", fullName: "Charlotte Hornets", abbreviation: "CHA", city: "Charlotte", conference: "East", division: "Southeast" },
  1610612741: { name: "Bulls", fullName: "Chicago Bulls", abbreviation: "CHI", city: "Chicago", conference: "East", division: "Central" },
  1610612739: { name: "Cavaliers", fullName: "Cleveland Cavaliers", abbreviation: "CLE", city: "Cleveland", conference: "East", division: "Central" },
  1610612765: { name: "Pistons", fullName: "Detroit Pistons", abbreviation: "DET", city: "Detroit", conference: "East", division: "Central" },
  1610612754: { name: "Pacers", fullName: "Indiana Pacers", abbreviation: "IND", city: "Indianapolis", conference: "East", division: "Central" },
  1610612748: { name: "Heat", fullName: "Miami Heat", abbreviation: "MIA", city: "Miami", conference: "East", division: "Southeast" },
  1610612749: { name: "Bucks", fullName: "Milwaukee Bucks", abbreviation: "MIL", city: "Milwaukee", conference: "East", division: "Central" },
  1610612752: { name: "Knicks", fullName: "New York Knicks", abbreviation: "NYK", city: "New York", conference: "East", division: "Atlantic" },
  1610612753: { name: "Magic", fullName: "Orlando Magic", abbreviation: "ORL", city: "Orlando", conference: "East", division: "Southeast" },
  1610612755: { name: "76ers", fullName: "Philadelphia 76ers", abbreviation: "PHI", city: "Philadelphia", conference: "East", division: "Atlantic" },
  1610612761: { name: "Raptors", fullName: "Toronto Raptors", abbreviation: "TOR", city: "Toronto", conference: "East", division: "Atlantic" },
  1610612764: { name: "Wizards", fullName: "Washington Wizards", abbreviation: "WAS", city: "Washington", conference: "East", division: "Southeast" },
  1610612742: { name: "Mavericks", fullName: "Dallas Mavericks", abbreviation: "DAL", city: "Dallas", conference: "West", division: "Southwest" },
  1610612743: { name: "Nuggets", fullName: "Denver Nuggets", abbreviation: "DEN", city: "Denver", conference: "West", division: "Northwest" },
  1610612744: { name: "Warriors", fullName: "Golden State Warriors", abbreviation: "GSW", city: "San Francisco", conference: "West", division: "Pacific" },
  1610612745: { name: "Rockets", fullName: "Houston Rockets", abbreviation: "HOU", city: "Houston", conference: "West", division: "Southwest" },
  1610612746: { name: "Clippers", fullName: "LA Clippers", abbreviation: "LAC", city: "Los Angeles", conference: "West", division: "Pacific" },
  1610612747: { name: "Lakers", fullName: "Los Angeles Lakers", abbreviation: "LAL", city: "Los Angeles", conference: "West", division: "Pacific" },
  1610612763: { name: "Grizzlies", fullName: "Memphis Grizzlies", abbreviation: "MEM", city: "Memphis", conference: "West", division: "Southwest" },
  1610612750: { name: "Timberwolves", fullName: "Minnesota Timberwolves", abbreviation: "MIN", city: "Minneapolis", conference: "West", division: "Northwest" },
  1610612740: { name: "Pelicans", fullName: "New Orleans Pelicans", abbreviation: "NOP", city: "New Orleans", conference: "West", division: "Southwest" },
  1610612760: { name: "Thunder", fullName: "Oklahoma City Thunder", abbreviation: "OKC", city: "Oklahoma City", conference: "West", division: "Northwest" },
  1610612756: { name: "Suns", fullName: "Phoenix Suns", abbreviation: "PHX", city: "Phoenix", conference: "West", division: "Pacific" },
  1610612757: { name: "Trail Blazers", fullName: "Portland Trail Blazers", abbreviation: "POR", city: "Portland", conference: "West", division: "Northwest" },
  1610612758: { name: "Kings", fullName: "Sacramento Kings", abbreviation: "SAC", city: "Sacramento", conference: "West", division: "Pacific" },
  1610612759: { name: "Spurs", fullName: "San Antonio Spurs", abbreviation: "SAS", city: "San Antonio", conference: "West", division: "Southwest" },
  1610612762: { name: "Jazz", fullName: "Utah Jazz", abbreviation: "UTA", city: "Salt Lake City", conference: "West", division: "Northwest" },
}

/** Look a team up by id. An id from a game or a story may be a team we do not know. */
export const TEAM_INFO: Partial<Record<number, TeamInfo>> = INFO

/** All thirty teams by name. */
export const TEAMS = Object.entries(INFO).map(([id, info]) => ({ id: Number(id), ...info }))
  .sort((a, b) => a.fullName.localeCompare(b.fullName))

export const abbr = (id: number) => TEAM_INFO[id]?.abbreviation ?? "NBA"
