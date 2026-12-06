// Validates every data/*.json file and checks data/index.json lists exactly those movies.
// Usage: node tools/dataset/check-data.mjs [dataDir]
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { validateEntry } from "./validate.mjs";
import { buildIndex } from "./dataset.mjs";

const dir = process.argv[2] ?? "data";
let failed = false;
const entries = [];

for (const name of readdirSync(dir).sort()) {
  if (name === "index.json" || !name.endsWith(".json")) continue;
  const m = /^(\d+)\.json$/.exec(name);
  if (!m) {
    console.error(`${name}: file names must be {tmdbId}.json`);
    failed = true;
    continue;
  }
  let entry;
  try {
    entry = JSON.parse(readFileSync(join(dir, name), "utf8"));
  } catch (e) {
    console.error(`${name}: not valid JSON (${e.message})`);
    failed = true;
    continue;
  }
  const problems = validateEntry(entry, Number(m[1]));
  for (const p of problems) console.error(`${name}: ${p}`);
  if (problems.length > 0) failed = true;
  else entries.push(entry);
}

const expected = JSON.stringify(buildIndex(entries, "x").movies);
let actual = null;
try {
  actual = JSON.stringify(JSON.parse(readFileSync(join(dir, "index.json"), "utf8")).movies);
} catch {
  // reported below
}
if (!failed && actual !== expected) {
  console.error("index.json is out of date. Run: node tools/dataset/build-index.mjs");
  failed = true;
}

console.log(`${entries.length} entries checked.`);
process.exit(failed ? 1 : 0);
