// Applies one submission issue to the dataset. Run by .github/workflows/submission.yml.
//
// Input (env):  ISSUE_BODY, ISSUE_AUTHOR, ACCEPT=1 when the repo owner accepted a conflict
// Output:       updated data/*.json, a comment in $RUNNER_TEMP (or ./),
//               and outcome / changed / tmdb_id in $GITHUB_OUTPUT.
//
// The issue body is untrusted. It is only ever parsed as JSON and checked field by field;
// the files we write are rebuilt from validated values, never copied from the issue.
import { appendFileSync, existsSync, readdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { validateSubmission, validateEntry } from "./validate.mjs";
import { mergeSubmission, buildIndex, parseIssueBody, toFileText } from "./dataset.mjs";

const dataDir = process.argv[2] ?? "data";
const outDir = process.env.RUNNER_TEMP ?? ".";
const author = process.env.ISSUE_AUTHOR ?? "";
const today = new Date().toISOString().slice(0, 10);

function output(values) {
  const lines = Object.entries(values).map(([k, v]) => `${k}=${v}`).join("\n") + "\n";
  if (process.env.GITHUB_OUTPUT) appendFileSync(process.env.GITHUB_OUTPUT, lines);
  else process.stdout.write(lines);
}

function finish(outcome, comment, { changed = false, tmdbId = "" } = {}) {
  writeFileSync(join(outDir, "comment.md"), comment + "\n");
  output({ outcome, changed: String(changed), tmdb_id: String(tmdbId) });
  process.exit(0);
}

const howToFix = "\n\nEdit the issue to fix it and I'll check again.";

if (!/^[A-Za-z0-9-]{1,39}$/.test(author)) finish("invalid", "Couldn't read your GitHub username.");

const parsed = parseIssueBody(process.env.ISSUE_BODY);
if (parsed.error) finish("invalid", `❌ ${parsed.error}${howToFix}`);

const sub = parsed.value;
const problems = validateSubmission(sub);
if (problems.length > 0) {
  finish("invalid", `❌ These times can't be added yet:\n\n${problems.map((p) => `- ${p}`).join("\n")}${howToFix}`);
}

const file = join(dataDir, `${sub.tmdbId}.json`);
const existing = existsSync(file) ? JSON.parse(readFileSync(file, "utf8")) : null;
const result = mergeSubmission(existing, sub, author, today, { replace: process.env.ACCEPT === "1" });

if (result.outcome === "duplicate") finish("duplicate", `👍 ${result.message}`, { tmdbId: sub.tmdbId });
if (result.outcome === "conflict") {
  const fmt = (cut) => "```json\n" + JSON.stringify({ runtimeSec: cut.runtimeSec, creditsStartSec: cut.creditsStartSec, scenes: cut.scenes }, null, 2) + "\n```";
  finish(
    "conflict",
    `🔍 ${result.message}\n\n**Saved now** (${result.existingCut.confirmations} confirmation(s)):\n${fmt(result.existingCut)}\n\n` +
      "**This submission:**\n" + fmt(sub) + "\n\nA maintainer will compare them. Adding the `accept` label replaces the saved times with these.",
    { tmdbId: sub.tmdbId },
  );
}

const entryProblems = validateEntry(result.entry, sub.tmdbId);
if (entryProblems.length > 0) {
  finish("invalid", `❌ The merged entry didn't pass checks:\n\n${entryProblems.map((p) => `- ${p}`).join("\n")}`);
}

writeFileSync(file, toFileText(result.entry));
const entries = readdirSync(dataDir)
  .filter((n) => /^\d+\.json$/.test(n))
  .map((n) => JSON.parse(readFileSync(join(dataDir, n), "utf8")));
writeFileSync(join(dataDir, "index.json"), toFileText(buildIndex(entries, today)));

const verb = result.outcome === "replaced" ? "🔁" : "✅";
finish(result.outcome, `${verb} ${result.message} It's live for everyone within a few hours.`, { changed: true, tmdbId: sub.tmdbId });
