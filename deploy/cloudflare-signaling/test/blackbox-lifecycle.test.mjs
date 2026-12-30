import assert from "node:assert/strict";
import { execFile } from "node:child_process";
import { existsSync } from "node:fs";
import { createServer } from "node:net";
import { resolve } from "node:path";
import { test } from "node:test";
import { promisify } from "node:util";

const root = resolve(import.meta.dirname, "..");

// Exercise the real Worker lifecycle with a controlled readiness response in the child only.
const script = `
  import { writeSync } from "node:fs";
  import { basename, dirname } from "node:path";

  const request = globalThis.fetch;
  globalThis.fetch = async (url, options) => {
    const response = await request(url, options);
    if (typeof url !== "string" || !url.startsWith("http://127.0.0.1:") || !url.endsWith("/readyz")) {
      return response;
    }
    const ready = await response.json();
    const state = basename(dirname(process.env.WRANGLER_LOG_PATH));
    writeSync(1, state + " " + new URL(url).port + "\\n");
    if (process.argv[1] === "interrupt") {
      process.emit("SIGINT");
    }
    return Response.json({ ...ready, activeRooms: 1 });
  };

  await import("./test/run-blackbox.mjs");
`;

for (const [mode, scenario] of [["nonempty", "a nonempty room directory"], ["interrupt", "SIGINT"]]) {
  test(`Worker releases storage and listener after ${scenario}`, async () => {
    const result = await promisify(execFile)(process.execPath, [
      "--input-type=module", "--eval", script, mode,
    ], { cwd: root, timeout: 45_000, windowsHide: true }).catch(error => error);

    assert.equal(result.code, mode === "interrupt" ? 130 : 1);
    assert.equal(result.killed, false);
    assert.ok(!result.stdout.includes("black-box tests passed"));
    assert.ok(!/[a-z]:[\\/]|file:|test-only-creation-key|token|secret/i.test(result.stdout + result.stderr));
    if (mode === "nonempty") {
      assert.ok(result.stderr.includes("readiness failed"));
    }

    const match = /^(blackbox-\w{6}) (\d+)$/m.exec(result.stdout);
    assert.ok(match);
    assert.ok(!existsSync(resolve(root, ".wrangler", match[1])));
    await new Promise((done, reject) => {
      const probe = createServer();
      probe.once("error", reject);
      probe.listen(Number(match[2]), "127.0.0.1", () => probe.close(done));
    });
  });
}
