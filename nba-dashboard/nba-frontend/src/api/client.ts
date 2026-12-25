const BASE = (import.meta.env.VITE_API_URL ?? "").replace(/\/+$/, "")

/** An answer from the API that was not a success. */
export class HttpError extends Error {
  constructor(readonly status: number) {
    super(`The API answered ${status}`)
  }
}

export async function getJson<T>(path: string, query: Record<string, string | number> = {}): Promise<T> {
  const search = Object.entries(query).map(([key, value]) => `${key}=${encodeURIComponent(value)}`).join("&")
  const response = await fetch(BASE + path + (search && `?${search}`))
  if (!response.ok) throw new HttpError(response.status)
  return await response.json() as T
}
