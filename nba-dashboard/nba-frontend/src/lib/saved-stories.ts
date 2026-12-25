import { storedList } from "./stored-list"

export type SavedStory = { id: string; edition: string; title: string; place: string }

const list = storedList("netball.saved-stories.v1", (value): value is SavedStory => {
  const story = value as SavedStory | null
  return !!story && [story.id, story.edition, story.title, story.place].every(field => typeof field === "string")
})

export const readSaved = list.read
export const writeSaved = (items: SavedStory[]) => list.write(items, true)
export const sameStory = (a: SavedStory, b: SavedStory) => a.edition === b.edition && a.id === b.id

export function restoreStories(current: SavedStory[], cleared: SavedStory[]) {
  return [...current, ...cleared.filter(old => !current.some(item => sameStory(item, old)))]
}

export const useSavedStories = list.useList
