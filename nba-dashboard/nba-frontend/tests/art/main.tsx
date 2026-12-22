import { createRoot } from "react-dom/client"
import { Edition, expiry } from "./Edition"
import "./paper.css"

const photo = new URLSearchParams(location.search).get("photo")
createRoot(document.getElementById("root")!).render(<Edition
  photo={photo === "expired" ? "file" : photo}
  at={photo === "expired" ? expiry : undefined}
/>)
