import { test } from "node:test";
import assert from "node:assert/strict";
import { validateSubmission, validateEntry } from "./validate.mjs";
import { mergeSubmission, buildIndex, parseIssueBody } from "./dataset.mjs";

const bbb = () => ({
  schema: 1,
  tmdbId: 10378,
  title: "Big Buck Bunny",
  runtimeSec: 634.6,
  creditsStartSec: 495,
  scenes: [{ type: "post", startSec: 618.8, endSec: 634.3 }],
});

test("a good submission passes", () => {
  assert.deepEqual(validateSubmission(bbb()), []);
});

test("verified no-scene submission passes", () => {
  assert.deepEqual(validateSubmission({ ...bbb(), creditsStartSec: undefined, scenes: [] }), []);
});

test("bad submissions are explained", () => {
  const p = validateSubmission({ ...bbb(), tmdbId: -1, scenes: [{ type: "post", startSec: 100, endSec: 90 }], extra: 1 });
  assert.ok(p.some((m) => m.includes("tmdbId")));
  assert.ok(p.some((m) => m.includes("endSec must be after startSec")));
  assert.ok(p.some((m) => m.includes('unknown field "extra"')));
});

test("scenes early in the movie are rejected", () => {
  const p = validateSubmission({ ...bbb(), creditsStartSec: undefined, scenes: [{ type: "mid", startSec: 100, endSec: 120 }] });
  assert.ok(p.some((m) => m.includes("too early")));
});

test("overlapping scenes are rejected", () => {
  const p = validateSubmission({
    ...bbb(),
    scenes: [
      { type: "mid", startSec: 500, endSec: 560 },
      { type: "post", startSec: 550, endSec: 600 },
    ],
  });
  assert.ok(p.some((m) => m.includes("overlaps")));
});

test("new movie is added with fromEndSec and one confirmation", () => {
  const r = mergeSubmission(null, bbb(), "tjklint", "2026-12-06");
  assert.equal(r.outcome, "added");
  assert.equal(r.entry.cuts[0].scenes[0].fromEndSec, 15.8);
  assert.deepEqual(validateEntry(r.entry, 10378), []);
});

test("matching times from someone else confirm the cut", () => {
  const first = mergeSubmission(null, bbb(), "tjklint", "2026-12-06").entry;
  const sub = { ...bbb(), runtimeSec: 635, scenes: [{ type: "post", startSec: 620, endSec: 634 }] };
  const r = mergeSubmission(first, sub, "someone", "2026-12-07");
  assert.equal(r.outcome, "confirmed");
  assert.equal(r.entry.cuts.length, 1);
  assert.equal(r.entry.cuts[0].confirmations, 2);
  assert.deepEqual(r.entry.cuts[0].contributors, ["tjklint", "someone"]);
  assert.equal(first.cuts[0].confirmations, 1, "input is not mutated");
});

test("the same person can't confirm twice", () => {
  const first = mergeSubmission(null, bbb(), "tjklint", "2026-12-06").entry;
  assert.equal(mergeSubmission(first, bbb(), "TJKlint", "2026-12-07").outcome, "duplicate");
});

test("different runtime adds a new cut", () => {
  const first = mergeSubmission(null, bbb(), "tjklint", "2026-12-06").entry;
  const ext = { ...bbb(), runtimeSec: 900, creditsStartSec: 760, scenes: [{ type: "post", startSec: 884, endSec: 899 }] };
  const r = mergeSubmission(first, ext, "someone", "2026-12-07");
  assert.equal(r.outcome, "added");
  assert.equal(r.entry.cuts.length, 2);
  assert.deepEqual(validateEntry(r.entry, 10378), []);
});

test("disagreeing times are a conflict and change nothing", () => {
  const first = mergeSubmission(null, bbb(), "tjklint", "2026-12-06").entry;
  const r = mergeSubmission(first, { ...bbb(), scenes: [] }, "someone", "2026-12-07");
  assert.equal(r.outcome, "conflict");
  assert.equal(r.entry, first);
  assert.equal(r.existingCut.scenes.length, 1);
});

test("a maintainer can accept a conflicting submission", () => {
  const first = mergeSubmission(null, bbb(), "tjklint", "2026-12-06").entry;
  const r = mergeSubmission(first, { ...bbb(), scenes: [] }, "someone", "2026-12-07", { replace: true });
  assert.equal(r.outcome, "replaced");
  assert.equal(r.entry.cuts.length, 1);
  assert.equal(r.entry.verdict, "none");
  assert.deepEqual(r.entry.cuts[0].contributors, ["someone"]);
  assert.deepEqual(validateEntry(r.entry, 10378), []);
});

test("index lists each movie's verdict and scene kinds", () => {
  const e = mergeSubmission(null, bbb(), "tjklint", "2026-12-06").entry;
  assert.deepEqual(buildIndex([e], "2026-12-06").movies, { 10378: { verdict: "scenes", mid: false, post: true, updated: "2026-12-06" } });
});

test("issue body JSON is found with or without fences", () => {
  const json = JSON.stringify(bbb());
  assert.equal(parseIssueBody(`### Submission\n\n\`\`\`json\n${json}\n\`\`\`\n`).value.tmdbId, 10378);
  assert.equal(parseIssueBody(`### Submission\n\n${json}\n\n### Notes\n\n_No response_`).value.tmdbId, 10378);
  assert.ok(parseIssueBody("hello").error);
  assert.ok(parseIssueBody("```json\n{nope}\n```").error);
});
