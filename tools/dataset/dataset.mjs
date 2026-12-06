// Pure dataset logic: merging a submission into an entry, building the index, reading an issue.
import { SCHEMA, verdictOf, withFromEnd } from "./validate.mjs";

// Two cuts are the same cut when their runtimes are this close (the plugin uses the same rule).
export const RUNTIME_TOLERANCE_SEC = 60;
// Two people agree on a time when they are this close.
export const TIME_TOLERANCE_SEC = 3;

const near = (a, b, tol = TIME_TOLERANCE_SEC) => Math.abs(a - b) <= tol;

function scenesAgree(a, b) {
  return a.length === b.length && a.every((s, i) => s.type === b[i].type && near(s.startSec, b[i].startSec) && near(s.endSec, b[i].endSec));
}

/**
 * Merges a validated submission into an existing entry (or null for a new movie).
 * Returns { outcome, entry, message }:
 *  - "added":     new movie, or a new cut of a known movie
 *  - "confirmed": matches an existing cut, so its confirmation count goes up
 *  - "duplicate": the same person already submitted this cut; nothing changes
 *  - "conflict":  disagrees with an existing cut; entry is unchanged and `existingCut` is the
 *                 cut it disagrees with, so a maintainer can compare
 *  - "replaced":  only with { replace: true }: the disagreeing cut is replaced by the submission
 */
export function mergeSubmission(existing, sub, contributor, today, { replace = false } = {}) {
  const incoming = withFromEnd({
    runtimeSec: sub.runtimeSec,
    ...(sub.creditsStartSec != null ? { creditsStartSec: sub.creditsStartSec } : {}),
    ...(sub.label ? { label: sub.label } : {}),
    scenes: sub.scenes,
  });

  if (!existing) {
    const entry = {
      schema: SCHEMA,
      tmdbId: sub.tmdbId,
      title: sub.title,
      verdict: verdictOf([incoming]),
      cuts: [{ ...incoming, confirmations: 1, contributors: [contributor] }],
      updated: today,
    };
    return { outcome: "added", entry, message: `Added ${sub.title}.` };
  }

  const entry = structuredClone(existing);
  const idx = entry.cuts.findIndex((c) => near(c.runtimeSec, sub.runtimeSec, RUNTIME_TOLERANCE_SEC));
  const finish = (outcome, message) => {
    entry.verdict = verdictOf(entry.cuts);
    entry.updated = today;
    return { outcome, entry, message };
  };

  if (idx < 0) {
    entry.cuts.push({ ...incoming, confirmations: 1, contributors: [contributor] });
    entry.cuts.sort((a, b) => a.runtimeSec - b.runtimeSec);
    return finish("added", `Added a new ${Math.round(sub.runtimeSec / 60)}-minute cut of ${entry.title}.`);
  }

  const cut = entry.cuts[idx];
  const creditsAgree = cut.creditsStartSec == null || incoming.creditsStartSec == null || near(cut.creditsStartSec, incoming.creditsStartSec, 2 * TIME_TOLERANCE_SEC);
  if (!scenesAgree(cut.scenes, incoming.scenes) || !creditsAgree) {
    if (replace) {
      entry.cuts[idx] = { ...incoming, confirmations: 1, contributors: [contributor] };
      return finish("replaced", `Replaced the saved times for ${entry.title} with these.`);
    }
    return {
      outcome: "conflict",
      entry: existing,
      existingCut: cut,
      message: `These times disagree with what's already saved for ${entry.title}.`,
    };
  }

  if (cut.contributors.some((c) => c.toLowerCase() === contributor.toLowerCase())) {
    return { outcome: "duplicate", entry: existing, message: `You already submitted these times for ${entry.title}. Thanks!` };
  }

  cut.confirmations += 1;
  cut.contributors.push(contributor);
  if (cut.creditsStartSec == null && incoming.creditsStartSec != null) cut.creditsStartSec = incoming.creditsStartSec;
  return finish("confirmed", `Confirmed ${entry.title}: ${cut.confirmations} people agree on these times.`);
}

/**
 * The index the plugin downloads first: which movies have data and what kind.
 * Kept small so one request tells the plugin which per-movie files to fetch.
 */
export function buildIndex(entries, today) {
  const movies = {};
  for (const e of [...entries].sort((a, b) => a.tmdbId - b.tmdbId)) {
    const scenes = e.cuts.flatMap((c) => c.scenes);
    movies[String(e.tmdbId)] = {
      verdict: e.verdict,
      mid: scenes.some((s) => s.type === "mid"),
      post: scenes.some((s) => s.type === "post"),
      updated: e.updated,
    };
  }
  return { schema: SCHEMA, updated: today, movies };
}

/**
 * Pulls the submission JSON out of an issue body. The issue form renders the field as a
 * ```json block; people who paste by hand may leave the fences off.
 */
export function parseIssueBody(body) {
  if (typeof body !== "string") return { error: "The issue is empty." };
  const fenced = /```(?:json)?\s*\n([\s\S]*?)\n\s*```/.exec(body);
  let text = fenced ? fenced[1] : null;
  if (!text) {
    const start = body.indexOf("{");
    const end = body.lastIndexOf("}");
    if (start < 0 || end <= start) return { error: "Couldn't find the submission JSON in the issue." };
    text = body.slice(start, end + 1);
  }
  if (text.length > 20_000) return { error: "The submission is too long." };
  try {
    return { value: JSON.parse(text) };
  } catch (e) {
    return { error: `The submission isn't valid JSON (${e.message}).` };
  }
}

/** Formats a JSON file the way the repo stores it. */
export const toFileText = (obj) => JSON.stringify(obj, null, 2) + "\n";
