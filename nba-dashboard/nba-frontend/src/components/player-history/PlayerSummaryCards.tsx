import type { PlayerHistoryMetrics } from "@/types/player-history"

export default function PlayerSummaryCards({ metrics }: { metrics: PlayerHistoryMetrics }) {
  const totals = [
    ["Games", metrics.totalGames.toLocaleString("en-US")],
    ["Seasons", String(metrics.seasonsCovered)],
    ["Minutes per game", metrics.avgMinutes.toFixed(1)],
    ["Points per game", metrics.avgPoints.toFixed(1)],
    ["Rebounds per game", metrics.avgRebounds.toFixed(1)],
    ["Assists per game", metrics.avgAssists.toFixed(1)],
  ]
  return <dl className="stats wide">{totals.map(([label, value]) => <div key={label}><dt>{label}</dt><dd>{value}</dd></div>)}</dl>
}
