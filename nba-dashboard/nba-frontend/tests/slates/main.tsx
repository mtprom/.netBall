import { createRoot } from "react-dom/client"
import { BrowserRouter } from "react-router-dom"
import { SlateReader } from "./SlateReader"
import "../../src/index.css"

createRoot(document.getElementById("root")!).render(
  <BrowserRouter>
    <SlateReader />
  </BrowserRouter>
)
