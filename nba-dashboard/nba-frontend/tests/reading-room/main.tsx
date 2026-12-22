import { createRoot } from "react-dom/client"
import { ReadingRoom } from "../../src/ReadingRoom"
import { issue } from "./issue"

createRoot(document.getElementById("root")!).render(<ReadingRoom issue={issue} />)
