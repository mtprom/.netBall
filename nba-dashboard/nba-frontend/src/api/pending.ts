// Only proposed Daily endpoints require the fixture flag.
import axios from "axios"
import { apiClient } from "./client"
import type { EditionListing, Paper } from "../types/daily"

export class Unavailable extends Error {}
export const PROPOSED = import.meta.env.VITE_PROPOSED_API === "1"

async function request<T>(path: string, params?: Record<string, string | number>): Promise<T> {
  if (!PROPOSED) throw new Unavailable(path)
  const { data } = await apiClient.get<T>(path, { params })
  return data
}

export const getEditions = async () => (await request<{ editions: EditionListing[] }>("/api/daily")).editions

/** Null means the server has no such record. A failed request throws. */
async function find<T>(path: string, params?: Record<string, string | number>): Promise<T | null> {
  try {
    return await request<T>(path, params)
  } catch (error) {
    if (axios.isAxiosError(error) && error.response?.status === 404) return null
    throw error
  }
}

/** The latest version of an issue unless a revision is named. */
export const getEdition = (date: string, revision?: number | null) =>
  find<Paper>(`/api/daily/${date}`, revision ? { revision } : undefined)
