import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

export default defineConfig({
  plugins: [react()],
  publicDir: "../../resources/brand",
  build: {
    outDir: "../PitWall.Server/wwwroot",
    emptyOutDir: true,
    sourcemap: false,
  },
  test: {
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    css: true,
    restoreMocks: true,
    // Several interaction tests render the full shell and run for ~3-5 seconds in
    // parallel on this Windows workspace. Keep the default meaningful while avoiding
    // false timeouts caused by concurrent suite load.
    testTimeout: 10_000,
  },
});
