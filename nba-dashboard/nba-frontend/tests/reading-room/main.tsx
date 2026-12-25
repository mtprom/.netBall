import { createRoot } from "react-dom/client"
import { RoomReader } from "./RoomReader"

createRoot(document.getElementById("root")!).render(<RoomReader search={window.location.search} />)
