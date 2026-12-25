export type Section = { path: string; label: string; brief: string; extra?: boolean | "narrow" }

/** Sections in reading order. `extra` sections move into the More menu on narrow screens, "narrow" ones only on the smallest phones. */
export const SECTIONS: Section[] = [
  { path: "/", label: "Daily", brief: "Daily" },
  { path: "/history", label: "History", brief: "History" },
  { path: "/player-history", label: "Player History", brief: "Players" },
  { path: "/games", label: "Today’s Games", brief: "Games" },
  { path: "/hot", label: "Hot", brief: "Hot" },
  { path: "/standings", label: "Standings", brief: "Standings", extra: "narrow" },
  { path: "/compare", label: "Compare", brief: "Compare", extra: true },
  { path: "/reading-room", label: "Reading Room", brief: "Reading", extra: true },
]
