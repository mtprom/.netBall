type Props = { date: string; editions: readonly string[] }

// Edition dates are ascending YYYY-MM-DD labels, independent of the browser's time zone.
export function EditionNavigation({ date, editions }: Props) {
  const previous = editions.filter(day => day < date).pop()
  const next = editions.find(day => day > date)

  function step(label: string, day?: string) {
    return day
      ? <a className="underline underline-offset-4" href={`?date=${day}`}>{label}</a>
      : <button className="opacity-50" type="button" disabled>{label}</button>
  }

  return (
    <nav aria-label="Edition navigation" className="mt-6 flex flex-wrap items-center justify-between gap-4 text-sm">
      {step("Previous", previous)}
      <form method="get" className="order-first flex w-full flex-wrap items-center justify-center gap-2 sm:order-none sm:w-auto">
        <label htmlFor="edition">Edition</label>
        <input type="date" id="edition" name="date" required defaultValue={date}
          className="rounded border border-current bg-transparent p-2" />
        <button className="rounded bg-[#20211f] px-3 py-2 text-white" type="submit">Go</button>
      </form>
      {step("Next", next)}
    </nav>
  )
}
