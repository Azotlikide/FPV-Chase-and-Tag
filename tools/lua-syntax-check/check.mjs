import { readFile } from "node:fs/promises";
import { resolve } from "node:path";
import { fileURLToPath } from "node:url";
import luaparse from "luaparse";

const toolDirectory = fileURLToPath(new URL(".", import.meta.url));
const repositoryRoot = resolve(toolDirectory, "..", "..");
const inputs = [
  "mods/FPVChaseAndTagTelemetry/scripts/main.lua",
  "tools/drone-profile-probe/FPVChaseAndTagDroneProfileProbe/Scripts/main.lua",
];

for (const relativePath of inputs) {
  const absolutePath = resolve(repositoryRoot, relativePath);
  const source = await readFile(absolutePath, "utf8");
  if (Buffer.byteLength(source, "utf8") > 1_048_576) {
    throw new Error(`Lua source exceeds the 1 MiB analysis bound: ${relativePath}`);
  }

  try {
    // luaparse's 5.3 grammar is a strict syntax lower bound for the subset
    // used by the UE4SS Lua 5.4 modules. Runtime behavior remains covered by
    // the separate module contract and isolated installation tests.
    luaparse.parse(source, {
      comments: false,
      locations: true,
      luaVersion: "5.3",
      scope: true,
      wait: false,
    });
  } catch (error) {
    throw new Error(`Lua syntax check failed for ${relativePath}: ${error.message}`, {
      cause: error,
    });
  }

  process.stdout.write(`PASS Lua syntax: ${relativePath}\n`);
}
