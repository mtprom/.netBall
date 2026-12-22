import type { Mark } from "@/lib/form"

const WORD = { W: "win", L: "loss" }

/** Results, oldest first. Wins are filled and losses are open, so color is never the only cue. */
export default function FormDots({ form }: { form: Mark[] }) {
  if (!form.length) return null
  return (
    <span className="form" role="img" aria-label={`Latest results, oldest first: ${form.map(mark => WORD[mark]).join(", ")}`}>
      {form.map((mark, i) => <i key={i} className={mark} />)}
    </span>
  )
}
