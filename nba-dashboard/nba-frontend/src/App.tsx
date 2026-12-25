import { Route, Routes } from "react-router-dom"
import Layout from "@/components/layout/Layout"
import ComparePage from "@/pages/ComparePage"
import DailyPage from "@/pages/DailyPage"
import GameCenterPage from "@/pages/GameCenterPage"
import GamePreviewPage from "@/pages/GamePreviewPage"
import HistoryPage from "@/pages/HistoryPage"
import HotPage from "@/pages/HotPage"
import PlayerHistoryPage from "@/pages/PlayerHistoryPage"
import ReadingRoomPage from "@/pages/ReadingRoomPage"
import StandingsPage from "@/pages/StandingsPage"

export default function App() {
  return (
    <Routes>
      <Route element={<Layout />}>
        <Route path="/" element={<DailyPage />} />
        <Route path="/daily" element={<DailyPage />} />
        <Route path="/reading-room" element={<ReadingRoomPage />} />
        <Route path="/games" element={<GamePreviewPage />} />
        <Route path="/games/:game" element={<GameCenterPage />} />
        <Route path="/player-history" element={<PlayerHistoryPage />} />
        <Route path="/standings" element={<StandingsPage />} />
        <Route path="/compare" element={<ComparePage />} />
        <Route path="/hot" element={<HotPage />} />
        <Route path="/history" element={<HistoryPage />} />
      </Route>
    </Routes>
  )
}
