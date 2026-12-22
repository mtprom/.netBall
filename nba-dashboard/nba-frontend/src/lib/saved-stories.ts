import { storedList } from "./stored-list"

export type SavedStory = { id: string; edition: string; title: string; place: string }

const list = storedList("netball.saved-stories.v1", (value): value is SavedStory => {
  const story = value as SavedStory | null
  return !!story && [story.id, story.edition, story.title, story.place].every(field => typeof field === "string")
})

export const writeSaved = list.write
export const useSavedStories = list.useList
