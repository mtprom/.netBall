import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react"
import Icon from "./Icon"

type Message = { text: string; action?: { label: string; run: () => void } }

const ToastContext = createContext<(message: Message) => void>(() => {})
export const useToast = () => useContext(ToastContext)

export function ToastProvider({ children }: { children: ReactNode }) {
  const [message, setMessage] = useState<Message | null>(null)
  const show = useCallback((next: Message) => setMessage(next), [])

  useEffect(() => {
    if (!message) return
    // Undo needs longer than a plain confirmation.
    const timer = window.setTimeout(() => setMessage(null), message.action ? 10000 : 3500)
    return () => window.clearTimeout(timer)
  }, [message])

  return (
    <ToastContext.Provider value={show}>
      {children}
      <div role="status" aria-live="polite">
        {message && (
          <div className="toast">
            <Icon name="check" />
            <span>{message.text}</span>
            {message.action && (
              <button type="button" onClick={() => { message.action!.run(); setMessage(null) }}>{message.action.label}</button>
            )}
          </div>
        )}
      </div>
    </ToastContext.Provider>
  )
}
