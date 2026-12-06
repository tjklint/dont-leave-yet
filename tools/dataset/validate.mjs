// Validation for dataset entries (data/{tmdbId}.json) and for submissions coming from the plugin.
// No dependencies, so the GitHub Action runs it with plain `node`.

export const SCHEMA = 1;

// Scenes and the credits have to sit in the last part of the file. 40% leaves room for
// short films (Big Buck Bunny's credits start 22% from the end).
const TAIL_FRACTION = 0.4;
const MAX_SCENES = 10;
const TYPES = new Set(["mid", "post"]);

const isNum = (v) => typeof v === "number" && Number.isFinite(v);
const round1 = (v) => Math.round(v * 10) / 10;

function unknownKeys(obj, allowed, where, problems) {
  for (const k of Object.keys(obj)) {
    if (!allowed.includes(k)) problems.push(`${where}: unknown field "${k}".`);
  }
}

function checkTitle(title, problems) {
  if (typeof title !== "string" || title.trim().length === 0 || title.length > 200) {
    problems.push("title must be 1-200 characters.");
  } else if (/[\u0000-\u001f\u007f]/.test(title)) {
    problems.push("title has control characters.");
  }
}

function checkTmdbId(id, problems) {
  if (!Number.isInteger(id) || id <= 0 || id > 99_999_999) problems.push("tmdbId must be a positive whole number.");
}

/**
 * Checks one cut: runtime, credits start and scenes. `where` prefixes messages.
 * Returns problems; empty when valid.
 */
export function validateCut(cut, where, { allowStats = false } = {}) {
  const problems = [];
  if (cut === null || typeof cut !== "object" || Array.isArray(cut)) return [`${where}: must be an object.`];

  const allowed = ["runtimeSec", "creditsStartSec", "scenes", "label"];
  if (allowStats) allowed.push("confirmations", "contributors");
  unknownKeys(cut, allowed, where, problems);

  const rt = cut.runtimeSec;
  if (!isNum(rt) || rt < 60 || rt > 36_000) {
    problems.push(`${where}: runtimeSec must be between 60 and 36000.`);
    return problems;
  }
  const tailStart = rt * (1 - TAIL_FRACTION);

  const cs = cut.creditsStartSec;
  if (cs !== undefined && cs !== null) {
    if (!isNum(cs) || cs <= 0 || cs >= rt) problems.push(`${where}: creditsStartSec must be inside the movie.`);
    else if (cs < tailStart) problems.push(`${where}: creditsStartSec is too early (credits start in the last 40% of the movie).`);
  }

  if (cut.label !== undefined && (typeof cut.label !== "string" || cut.label.length > 40 || /[\u0000-\u001f]/.test(cut.label))) {
    problems.push(`${where}: label must be a short string.`);
  }

  if (!Array.isArray(cut.scenes)) {
    problems.push(`${where}: scenes must be a list (empty means verified no scene).`);
    return problems;
  }
  if (cut.scenes.length > MAX_SCENES) problems.push(`${where}: at most ${MAX_SCENES} scenes.`);

  let prevEnd = -1;
  cut.scenes.forEach((s, i) => {
    const sw = `${where} scene ${i + 1}`;
    if (s === null || typeof s !== "object") {
      problems.push(`${sw}: must be an object.`);
      return;
    }
    unknownKeys(s, ["type", "startSec", "endSec", "fromEndSec"], sw, problems);
    if (!TYPES.has(s.type)) problems.push(`${sw}: type must be "mid" or "post".`);
    if (!isNum(s.startSec) || !isNum(s.endSec) || s.endSec <= s.startSec) {
      problems.push(`${sw}: endSec must be after startSec.`);
      return;
    }
    if (s.endSec > rt + 1) problems.push(`${sw}: ends after the movie.`);
    if (s.startSec < tailStart) problems.push(`${sw}: starts too early (scenes are in the last 40% of the movie).`);
    if (isNum(cs) && s.startSec < cs) problems.push(`${sw}: starts before the credits.`);
    if (s.startSec < prevEnd) problems.push(`${sw}: overlaps the scene before it or is out of order.`);
    prevEnd = s.endSec;
  });

  if (allowStats) {
    if (!Number.isInteger(cut.confirmations) || cut.confirmations < 1) problems.push(`${where}: confirmations must be at least 1.`);
    if (!Array.isArray(cut.contributors) || cut.contributors.some((c) => typeof c !== "string" || !/^[A-Za-z0-9-]{1,39}$/.test(c))) {
      problems.push(`${where}: contributors must be GitHub usernames.`);
    }
  }
  return problems;
}

/**
 * Checks a submission as the plugin produces it:
 * { schema, tmdbId, title, runtimeSec, creditsStartSec?, scenes: [{ type, startSec, endSec }] }
 * An empty scenes list means "watched it, there is no scene".
 */
export function validateSubmission(sub) {
  if (sub === null || typeof sub !== "object" || Array.isArray(sub)) return ["Submission must be a JSON object."];
  const problems = [];
  unknownKeys(sub, ["schema", "tmdbId", "title", "runtimeSec", "creditsStartSec", "scenes", "label"], "submission", problems);
  if (sub.schema !== SCHEMA) problems.push(`schema must be ${SCHEMA}.`);
  checkTmdbId(sub.tmdbId, problems);
  checkTitle(sub.title, problems);
  const { schema, tmdbId, title, ...cut } = sub;
  problems.push(...validateCut(cut, "submission"));
  return problems;
}

/** Checks a whole data/{tmdbId}.json entry. `fileId` is the id from the file name. */
export function validateEntry(entry, fileId) {
  if (entry === null || typeof entry !== "object" || Array.isArray(entry)) return ["Entry must be a JSON object."];
  const problems = [];
  unknownKeys(entry, ["schema", "tmdbId", "title", "verdict", "cuts", "updated"], "entry", problems);
  if (entry.schema !== SCHEMA) problems.push(`schema must be ${SCHEMA}.`);
  checkTmdbId(entry.tmdbId, problems);
  if (fileId !== undefined && entry.tmdbId !== fileId) problems.push(`tmdbId ${entry.tmdbId} does not match the file name ${fileId}.`);
  checkTitle(entry.title, problems);
  if (typeof entry.updated !== "string" || !/^\d{4}-\d{2}-\d{2}$/.test(entry.updated)) problems.push("updated must be YYYY-MM-DD.");
  if (!Array.isArray(entry.cuts) || entry.cuts.length === 0) {
    problems.push("cuts must have at least one cut.");
    return problems;
  }
  entry.cuts.forEach((c, i) => problems.push(...validateCut(c, `cut ${i + 1}`, { allowStats: true })));
  if (problems.length === 0) {
    entry.cuts.forEach((c, i) => {
      c.scenes.forEach((s, j) => {
        if (s.fromEndSec !== round1(c.runtimeSec - s.startSec)) problems.push(`cut ${i + 1} scene ${j + 1}: fromEndSec should be ${round1(c.runtimeSec - s.startSec)}.`);
      });
    });
    if (entry.verdict !== verdictOf(entry.cuts)) problems.push(`verdict should be "${verdictOf(entry.cuts)}".`);
  }
  return problems;
}

/** "scenes" when any cut has a scene, otherwise "none" (verified there is no scene). */
export function verdictOf(cuts) {
  return cuts.some((c) => c.scenes.length > 0) ? "scenes" : "none";
}

/** Adds fromEndSec to each scene (used to match other cuts by distance from the end). */
export function withFromEnd(cut) {
  return {
    ...cut,
    scenes: cut.scenes.map((s) => ({ type: s.type, startSec: s.startSec, endSec: s.endSec, fromEndSec: round1(cut.runtimeSec - s.startSec) })),
  };
}
