import { execFile } from "node:child_process";
import { rmSync } from "node:fs";
import { mkdir, mkdtemp, readFile } from "node:fs/promises";
import { createServer } from "node:net";
import { resolve } from "node:path";
import process from "node:process";
import { promisify } from "node:util";

const root = resolve(import.meta.dirname, "..");
const loopback = "127.0.0.1";
const creationKey = "test-only-creation-key-32-bytes-minimum";
const interrupt = new AbortController();
const cancel = () => interrupt.abort();
process.once("SIGINT", cancel);
process.once("SIGTERM", cancel);

let watchdog;
let stage;
let worker;
let state;

try {
  guard("startup", 30_000);
  await mkdir(resolve(root, ".wrangler"), { recursive: true });
  state = await mkdtemp(resolve(root, ".wrangler/blackbox-"));
  // Wait for Wrangler's log writes. Miniflare also exits directly on SIGINT/SIGTERM.
  process.once("exit", cleanupState);
  Object.assign(process.env, {
    FPVCT_SIGNALING_CREATION_KEY: creationKey,
    CLOUDFLARE_CF_FETCH_ENABLED: "false",
    CLOUDFLARE_LOAD_DEV_VARS_FROM_DOT_ENV: "false",
    WRANGLER_SEND_METRICS: "false",
    WRANGLER_LOG_PATH: resolve(state, "logs"),
    XDG_CONFIG_HOME: resolve(state, "config"),
  });

  const { unstable_dev } = await import("wrangler");
  worker = await unstable_dev(resolve(root, "src/index.ts"), {
    config: resolve(root, "wrangler.jsonc"),
    ip: loopback,
    port: 0,
    local: true,
    logLevel: "none",
    persist: true,
    persistTo: resolve(state, "storage"),
    // An explicit envFiles entry prevents discovery of a developer's .dev.vars.
    envFiles: [resolve(state, "test.env")],
    vars: { FPVCT_SIGNALING_CREATION_KEY: creationKey, FPVCT_ALLOW_INSECURE_LOOPBACK: "true" },
    experimental: { disableDevRegistry: true, disableExperimentalWarning: true, forceLocal: true },
  });

  guard("readiness", 10_000);
  if (worker.address !== loopback || !Number.isInteger(worker.port) || worker.port <= 0 || worker.port > 65535) {
    throw new Error("Invalid local endpoint.");
  }
  const endpoint = `http://${loopback}:${worker.port}`;
  const response = await fetch(`${endpoint}/readyz`, {
    redirect: "error",
    signal: AbortSignal.any([interrupt.signal, AbortSignal.timeout(5_000)]),
  });
  const ready = await response.json();
  if (!response.ok || ready.status !== "ready" || ready.securityReady !== true ||
      ready.storageReady !== true || ready.activeRooms !== 0) {
    throw new Error("Expected a ready, empty directory.");
  }

  guard("Vitest", 160_000);
  await runTests(endpoint);
} catch {
  fail(`Local signaling ${stage} failed.`);
} finally {
  guard("teardown", 15_000);
  try {
    if (worker) {
      await worker.stop();
      await verifyReleased(worker.port);
      console.log("Local signaling worker stopped and loopback port released.");
    }
  } catch {
    fail("Local signaling teardown failed.");
  }
  if (interrupt.signal.aborted) {
    fail("Local signaling checks interrupted.");
  }
  watchdog.unref();
}

async function runTests(endpoint) {
  const report = resolve(state, "tests.json");
  const execution = await promisify(execFile)(process.execPath, [
    resolve(root, "node_modules/vitest/vitest.mjs"),
    "run", "--config", "vitest.blackbox.config.ts", "--pool=threads", "--reporter=json",
    "--outputFile", report,
  ], {
    cwd: root,
    env: { ...process.env, FPVCT_TEST_BASE_URL: endpoint },
    signal: interrupt.signal,
    timeout: 150_000,
    killSignal: "SIGKILL",
    windowsHide: true,
  }).catch(() => null);
  const { success, numPassedTests, numTotalTests, testResults } = JSON.parse(await readFile(report, "utf8"));
  if (!execution || !success || !Number.isSafeInteger(numTotalTests) || numTotalTests <= 0 ||
      numPassedTests !== numTotalTests) {
    const failed = testResults.flatMap((file) => file.assertionResults)
      .flatMap((test, index) => test.status === "passed" ? [] : [index + 1]);
    if (failed.length > 0) {
      console.error(`Check black-box case numbers ${failed.join(", ")}.`);
    }
    throw new Error("Expected all black-box tests to pass.");
  }
  console.log(`Local signaling black-box tests passed (${numPassedTests}/${numTotalTests}).`);
}

function verifyReleased(port) {
  return new Promise((done, reject) => {
    const probe = createServer();
    probe.once("error", reject);
    probe.listen({ host: loopback, port, exclusive: true }, () => {
      probe.close((error) => error ? reject(error) : done());
    });
  });
}

function cleanupState() {
  try {
    rmSync(state, { recursive: true, maxRetries: 3 });
  } catch {
    fail("Local signaling temporary state cleanup failed.");
  }
}

function guard(name, milliseconds) {
  clearTimeout(watchdog);
  stage = name;
  watchdog = setTimeout(() => {
    fail(`Local signaling ${stage} timed out.`);
    process.exit(1);
  }, milliseconds);
}

function fail(message) {
  process.stderr.write(`${message}\n`);
  process.exitCode = 1;
}
