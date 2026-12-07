import { test } from "node:test";
import assert from "node:assert/strict";
import { mkdtempSync, readFileSync, writeFileSync, existsSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { addAll, parseArgs } from "./add.mjs";

const marvels = {
  schema: 1,
  tmdbId: 609681,
  title: "The Marvels",
  runtimeSec: 6284.3,
  creditsStartSec: 5593,
  scenes: [{ type: "mid", startSec: 5755, endSec: 5848 }],
};

function setup() {
  const dir = mkdtempSync(join(tmpdir(), "dly-add-"));
  const data = join(dir, "data");
  writeFileSync(join(dir, "placeholder"), "");
  const sub = join(dir, "609681.submission.json");
  writeFileSync(sub, JSON.stringify(marvels));
  return { dir, data, sub };
}

test("parses the command line", () => {
  assert.deepEqual(parseArgs(["--contributor", "tjklint", "--replace", "a.json", "b.json"]), {
    contributor: "tjklint", replace: true, data: "data", files: ["a.json", "b.json"],
  });
});

test("adds a reviewed submission and rebuilds the index", async () => {
  const { dir, sub } = setup();
  const data = join(dir, "d");
  (await import("node:fs")).mkdirSync(data);

  const report = addAll({ contributor: "tjklint", replace: false, data, files: [sub] }, "2026-12-07");

  assert.match(report[0], /^✓ The Marvels/);
  const entry = JSON.parse(readFileSync(join(data, "609681.json"), "utf8"));
  assert.equal(entry.cuts[0].scenes[0].startSec, 5755);
  assert.deepEqual(entry.cuts[0].contributors, ["tjklint"]);
  const index = JSON.parse(readFileSync(join(data, "index.json"), "utf8"));
  assert.equal(index.movies["609681"].mid, true);

  // The same times again only confirm.
  const again = addAll({ contributor: "someone-else", replace: false, data, files: [sub] }, "2026-12-07");
  assert.match(again[0], /^✓/);
  assert.equal(JSON.parse(readFileSync(join(data, "609681.json"), "utf8")).cuts[0].confirmations, 2);
});

test("bad files are reported, not written", async () => {
  const { dir } = setup();
  const data = join(dir, "d");
  (await import("node:fs")).mkdirSync(data);
  const bad = join(dir, "bad.json");
  writeFileSync(bad, JSON.stringify({ ...marvels, scenes: [{ type: "mid", startSec: 100, endSec: 120 }] }));

  const report = addAll({ contributor: "tjklint", replace: false, data, files: [bad] });

  assert.match(report[0], /^✗/);
  assert.equal(existsSync(join(data, "index.json")), false);
});

test("needs a contributor", () => {
  assert.throws(() => addAll({ contributor: null, files: [] }), /contributor/);
});
