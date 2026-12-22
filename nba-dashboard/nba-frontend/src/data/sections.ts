export type Section = { path: string; label: string; brief: string; extra?: boolean }

/** Sections in reading order. `extra` sections move into the More menu on narrow screens. */
export const SECTIONS: Section[] = [
  { path: "/daily", label: "Daily", brief: "Daily" },
  { path: "/history", label: "History", brief: "History" },
  { path: "/player-history", label: "Player History", brief: "Players" },
  { path: "/games", label: "Today’s Games", brief: "Games" },
  { path: "/hot", label: "Hot", brief: "Hot" },
  { path: "/standings", label: "Standings", brief: "Standings" },
]
