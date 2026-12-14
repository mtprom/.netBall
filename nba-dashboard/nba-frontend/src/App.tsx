import { Routes, Route } from "react-router-dom"
import GamePreviewPage from "@/pages/GamePreviewPage"
import StandingsPage from "@/pages/StandingsPage"
import HotPage from "@/pages/HotPage"
import DailyPage from "@/pages/DailyPage"
import HistoryPage from "@/pages/HistoryPage"
import PlayerHistoryPage from "@/pages/PlayerHistoryPage"

export default function App() {
  return (
    <div className="min-h-screen bg-background">
      <Routes>
        <Route path="/" element={<HistoryPage />} />
        <Route path="/daily" element={<DailyPage />} />
        <Route path="/games" element={<GamePreviewPage />} />
        <Route path="/player-history" element={<PlayerHistoryPage />} />
        <Route path="/standings" element={<StandingsPage />} />
        <Route path="/hot" element={<HotPage />} />
        <Route path="/history" element={<HistoryPage />} />
      </Routes>
    </div>
  )
}
