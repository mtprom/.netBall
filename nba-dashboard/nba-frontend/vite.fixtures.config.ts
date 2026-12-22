// Offline design server with a fictional league. `npm run build` never reads this file.
import { defineConfig, mergeConfig, type UserConfig } from "vite"
import { fixtureServer } from "./dev/fixtures/api"
import base from "./vite.config"

const { server, ...shared } = base as UserConfig
void server // The real proxy target is not used offline.
export default defineConfig(mergeConfig(shared, {
  plugins: [fixtureServer()],
  define: { "import.meta.env.VITE_FIXTURES": '"1"', "import.meta.env.VITE_PROPOSED_API": '"1"' },
}))
