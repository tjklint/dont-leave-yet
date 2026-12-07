// Adds reviewed submissions (from dly-scout's review page, or saved by hand) to the dataset.
//
//   node tools/dataset/add.mjs --contributor <github-user> [--replace] [--data data] file.json...
//
// Each file is one submission in the same format the plugin's Share button sends. They go
// through the same checks and merge as GitHub submissions, then data/index.json is rebuilt.
import { existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { validateEntry, validateSubmission } from "./validate.mjs";
import { buildIndex, mergeSubmission, toFileText } from "./dataset.mjs";

export function parseArgs(argv) {
  const opts = { contributor: null, replace: false, data: "data", files: [] };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--contributor") opts.contributor = argv[++i];
    else if (a === "--data") opts.data = argv[++i];
    else if (a === "--replace") opts.replace = true;
    else opts.files.push(a);
  }
  return opts;
}

/** Applies submissions to the data folder. Returns one line per file. */
export function addAll(opts, today = new Date().toISOString().slice(0, 10)) {
  if (!/^[A-Za-z0-9-]{1,39}$/.test(opts.contributor ?? "")) throw new Error("--contributor must be a GitHub username.");

  const report = [];
  let changed = false;
  for (const path of opts.files) {
    let sub;
    try {
      sub = JSON.parse(readFileSync(path, "utf8"));
    } catch (e) {
      report.push(`✗ ${path}: not JSON (${e.message})`);
      continue;
    }
    const problems = validateSubmission(sub);
    if (problems.length) {
      report.push(`✗ ${path}: ${problems.join(" ")}`);
      continue;
    }

    const file = join(opts.data, `${sub.tmdbId}.json`);
    const existing = existsSync(file) ? JSON.parse(readFileSync(file, "utf8")) : null;
    const result = mergeSubmission(existing, sub, opts.contributor, today, { replace: opts.replace });
    if (result.outcome === "duplicate" || result.outcome === "conflict") {
      report.push(`${result.outcome === "conflict" ? "!" : "="} ${sub.title}: ${result.message}${result.outcome === "conflict" ? " (use --replace to overwrite)" : ""}`);
      continue;
    }
    const entryProblems = validateEntry(result.entry, sub.tmdbId);
    if (entryProblems.length) {
      report.push(`✗ ${sub.title}: ${entryProblems.join(" ")}`);
      continue;
    }
    writeFileSync(file, toFileText(result.entry));
    changed = true;
    report.push(`✓ ${sub.title}: ${result.message}`);
  }

  if (changed) {
    const entries = readdirSync(opts.data)
      .filter((n) => /^\d+\.json$/.test(n))
      .map((n) => JSON.parse(readFileSync(join(opts.data, n), "utf8")));
    writeFileSync(join(opts.data, "index.json"), toFileText(buildIndex(entries, today)));
  }
  return report;
}

if (import.meta.url === `file://${process.argv[1]}`) {
  try {
    const report = addAll(parseArgs(process.argv.slice(2)));
    console.log(report.join("\n") || "Nothing to add.");
  } catch (e) {
    console.error(e.message);
    process.exit(1);
  }
}
