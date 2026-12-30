import { mkdirSync } from "node:fs";
import { tmpdir } from "node:os";
import { resolve } from "node:path";
import { cloudflareTest } from "@cloudflare/vitest-plugin";
import { defineConfig } from "vitest/config";

// Miniflare appends long object IDs to SQLite paths. Prefer the shorter Windows temp root.
const localTemp = resolve(import.meta.dirname, "../../artifacts");
if (process.platform === "win32" && localTemp.length < tmpdir().length) {
  mkdirSync(localTemp, { recursive: true });
  process.env.TEMP = localTemp;
  process.env.TMP = localTemp;
}

const testCreationKey = "test-only-creation-key-32-bytes-minimum";
process.env.FPVCT_SIGNALING_CREATION_KEY = testCreationKey;
process.env.CLOUDFLARE_CF_FETCH_ENABLED = "false";
process.env.WRANGLER_SEND_METRICS = "false";

export default defineConfig({
  plugins: [
    cloudflareTest({
      remoteBindings: false,
      wrangler: { configPath: "./wrangler.jsonc" },
      miniflare: {
        bindings: {
          FPVCT_SIGNALING_CREATION_KEY: testCreationKey,
        },
      },
    }),
  ],
  test: {
    include: ["test/signaling.test.ts"],
    testTimeout: 15_000,
  },
});
