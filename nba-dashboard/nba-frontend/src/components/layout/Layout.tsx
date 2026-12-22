import { useEffect, useRef } from "react"
import { Outlet, useLocation } from "react-router-dom"
import { ToastProvider } from "../paper/Toast"
import Footer from "./Footer"
import Masthead from "./Masthead"

export default function Layout() {
  const { pathname } = useLocation()
  const main = useRef<HTMLElement>(null)
  const first = useRef(pathname)

  // A new section starts at the top, with keyboard and screen reader focus on its content.
  useEffect(() => {
    if (first.current === pathname) return
    first.current = ""
    window.scrollTo(0, 0)
    main.current?.focus({ preventScroll: true })
  }, [pathname])

  return (
    <ToastProvider>
      <a className="skip" href="#content">Skip to content</a>
      {import.meta.env.VITE_FIXTURES && (
        <div className="sample" role="note">
          <div className="wrap"><b>Sample data</b><small>Fictional players and results</small></div>
        </div>
      )}
      <Masthead />
      <main ref={main} id="content" className="wrap" tabIndex={-1}><Outlet /></main>
      <Footer />
    </ToastProvider>
  )
}
