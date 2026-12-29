const FOLD: Record<string, string> = { đ: "d", ø: "o", ł: "l", ı: "i", ß: "ss", æ: "ae", œ: "oe" }

/** Lowercase, accent-free text for matching names such as "Dončić" and "Đurović". */
export function fold(text: string): string {
  return text.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase()
    .replace(/[đøłıßæœ]/g, c => FOLD[c]).replace(/[’'.]/g, "").replace(/\s+/g, " ").trim()
}

export function slug(text: string): string {
  return fold(text).replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "")
}

export function chicagoDate(now = new Date()): string {
  return new Intl.DateTimeFormat("sv-SE", { timeZone: "America/Chicago" }).format(now)
}

/** The edition an address asks for. A missing, impossible or future date means today's paper. */
export function editionDate(asked: string | null, today: string): string {
  const day = asked && /^\d{4}-\d\d-\d\d$/.test(asked) ? new Date(`${asked}T00:00:00Z`) : null
  return asked && day && Number.isFinite(day.getTime()) && day.toISOString().startsWith(asked) && asked <= today ? asked : today
}

/** Formats a calendar day without shifting it through the reader's time zone. */
export function formatDay(day: string, options: Intl.DateTimeFormatOptions = { month: "short", day: "numeric", year: "numeric" }): string {
  return new Intl.DateTimeFormat("en-US", { ...options, timeZone: "UTC" }).format(new Date(`${day.slice(0, 10)}T00:00:00Z`))
}

export function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(part => !/^(jr|sr|i{2,3}|iv|v)\.?$/i.test(part))
  return ((parts[0]?.[0] ?? "") + (parts.length > 1 ? parts[parts.length - 1][0] : "")).toUpperCase() || "–"
}

export function signed(value: number, digits = 1): string {
  const text = Math.abs(value).toFixed(digits)
  return Number(text) === 0 ? text : `${value > 0 ? "+" : "−"}${text}`
}

export function plural(count: number, noun: string, many = `${noun}s`): string {
  return `${count.toLocaleString("en-US")} ${count === 1 ? noun : many}`
}

export function percent(value: number, digits = 1): string {
  return `${(value * 100).toFixed(digits)}%`
}

/** Keeps scores such as 139–113 on one line inside running text. */
export function prose(text: string): string {
  return text.replace(/(\d)–(?=\d)/g, "$1\u2060–\u2060")
}

/** Letters in the longest word, for sizing a headline so that no word has to break. */
export function longestWord(text: string): number {
  return Math.max(1, ...text.split(/[\s–—-]+/).map(word => word.length))
}
