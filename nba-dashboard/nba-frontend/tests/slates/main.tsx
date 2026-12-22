import { createRoot } from "react-dom/client"
import { BrowserRouter } from "react-router-dom"
import { DailyView } from "../../src/pages/DailyPage"
import "../../src/index.css"
import { quiet, outage } from "./examples"

const paper = new URLSearchParams(location.search).has("outage") ? outage : quiet

createRoot(document.getElementById("root")!).render(
  <BrowserRouter>
    <DailyView demo paper={paper} message="" />
  </BrowserRouter>
)
