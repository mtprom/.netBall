import { getEditions } from "../../api/pending"
import { useRequest } from "../../hooks/useRequest"

/** Dates that have an edition, oldest first. Empty until a calendar is available. */
export function useEditionDates(): string[] {
  const { data } = useRequest("editions", getEditions)
  return data?.map(edition => edition.date).sort() ?? []
}
