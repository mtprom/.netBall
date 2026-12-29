import path from "path"
import react from "@vitejs/plugin-react"
import { defineConfig } from "vite"

export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: {
      "@": path.resolve(__dirname, "./src"),
    },
  },
  // The browsers the site already supported. Vite 7 would otherwise drop Safari 14 and 15.
  build: { target: ["es2020", "edge88", "firefox78", "chrome87", "safari14"] },
  server: {
    proxy: {
      "/api": {
        target: process.env.API_URL ?? "http://localhost:5000",
        changeOrigin: true,
      },
    },
  },
})
