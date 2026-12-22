/// <reference types="vite/client" />

interface ImportMetaEnv {
  readonly VITE_API_URL?: string
  /** Set only by vite.fixtures.config.ts. Marks every page as sample data. */
  readonly VITE_FIXTURES?: string
}
