import { Route, Routes } from "react-router-dom"
import Layout from "@/components/layout/Layout"
import DailyPage from "@/pages/DailyPage"
import GamePreviewPage from "@/pages/GamePreviewPage"
import HistoryPage from "@/pages/HistoryPage"
import HotPage from "@/pages/HotPage"
import PlayerHistoryPage from "@/pages/PlayerHistoryPage"
import StandingsPage from "@/pages/StandingsPage"

export default function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route path="/" element={<HistoryPage />} />
        <Route path="/daily" element={<DailyPage />} />
        <Route path="/games" element={<GamePreviewPage />} />
        <Route path="/player-history" element={<PlayerHistoryPage />} />
        <Route path="/standings" element={<StandingsPage />} />
        <Route path="/hot" element={<HotPage />} />
        <Route path="/history" element={<HistoryPage />} />
      </Route>
    </Routes>
  )
}
