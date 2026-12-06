// Rebuilds data/index.json from the per-movie files.
// Usage: node tools/dataset/build-index.mjs [dataDir]
import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { buildIndex, toFileText } from "./dataset.mjs";

const dir = process.argv[2] ?? "data";
const entries = readdirSync(dir)
  .filter((n) => /^\d+\.json$/.test(n))
  .map((n) => JSON.parse(readFileSync(join(dir, n), "utf8")));

const today = new Date().toISOString().slice(0, 10);
writeFileSync(join(dir, "index.json"), toFileText(buildIndex(entries, today)));
console.log(`index.json lists ${entries.length} movies.`);
