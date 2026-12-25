export const SECTIONS = [
  { path: "/", label: "Daily" },
  { path: "/games", label: "Games" },
  { path: "/player-history", label: "Players" },
  { path: "/history", label: "Teams" },
  { path: "/hot", label: "Hot" },
  { path: "/standings", label: "Standings" },
]

export function sectionPath(pathname: string) {
  const path = pathname.replace(/\/+$/, "").toLowerCase()
  if (!path || path === "/daily" || path === "/reading-room") return "/"
  if (path === "/compare") return "/player-history"
  if (path.startsWith("/games/")) return "/games"
  return path
}
