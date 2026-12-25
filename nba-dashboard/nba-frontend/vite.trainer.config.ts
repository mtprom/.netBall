// Private trainer page, kept out of the public site. See ops/PRIVATE-TRAINER.md.
import { defineConfig, mergeConfig } from "vite"
import base from "./vite.config"

export default defineConfig(mergeConfig(base, {
  build: { outDir: "dist-trainer", rollupOptions: { input: "trainer.html" } },
}))
