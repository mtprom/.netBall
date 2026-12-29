/** The name across the back: everything after the first name, or the only name there is. */
export function jerseyName(playerName: string): string {
  const [first, ...rest] = playerName.trim().split(/\s+/)
  return (rest.length ? rest.join(" ") : first).toLocaleUpperCase("en")
}

/** Letter size, in the drawing's units, that keeps the name between the armholes. */
export const jerseyLetters = (name: string) => Math.min(66, Math.floor(420 / (Math.max(1, name.length) * 0.74)))
