// Pure helpers for the Jellyfin plugin repository manifest (the URL people add under
// Dashboard → Plugins → Repositories). Format: an array of plugins, each with versions.

/** "v0.2.0" or "0.2.0" → "0.2.0.0" (Jellyfin uses four-part versions). */
export function toPluginVersion(tag) {
  const m = /^v?(\d+)\.(\d+)\.(\d+)(?:\.(\d+))?$/.exec(tag);
  if (!m) throw new Error(`Not a version tag: ${tag}`);
  return [m[1], m[2], m[3], m[4] ?? "0"].join(".");
}

const compareVersions = (a, b) => {
  const pa = a.split(".").map(Number);
  const pb = b.split(".").map(Number);
  for (let i = 0; i < 4; i++) if (pa[i] !== pb[i]) return pb[i] - pa[i];
  return 0;
};

/** The meta.json Jellyfin reads from the plugin folder. */
export function buildMeta(plugin, { version, changelog, timestamp }) {
  return {
    category: plugin.category,
    changelog,
    description: plugin.description,
    guid: plugin.guid,
    name: plugin.name,
    overview: plugin.overview,
    owner: plugin.owner,
    targetAbi: plugin.targetAbi,
    timestamp,
    version,
    status: "Active",
    autoUpdate: true,
    assemblies: plugin.artifacts,
  };
}

/**
 * Adds a version to the manifest (newest first). Re-releasing the same version replaces it.
 * Returns a new array; the input is not changed.
 */
export function addVersion(manifest, plugin, entry) {
  const list = structuredClone(Array.isArray(manifest) ? manifest : []);
  let item = list.find((p) => p.guid === plugin.guid);
  if (!item) {
    item = { guid: plugin.guid, versions: [] };
    list.push(item);
  }
  Object.assign(item, {
    name: plugin.name,
    description: plugin.description,
    overview: plugin.overview,
    owner: plugin.owner,
    category: plugin.category,
  });
  item.versions = [entry, ...(item.versions ?? []).filter((v) => v.version !== entry.version)].sort((a, b) =>
    compareVersions(a.version, b.version),
  );
  // Keep the key order Jellyfin's own manifests use, with versions last.
  const { versions, ...rest } = item;
  Object.keys(item).forEach((k) => delete item[k]);
  Object.assign(item, rest, { versions });
  return list;
}

/** Turns commit subjects into a changelog: only user-facing feat/fix, without the prefix. */
export function changelogFrom(subjects) {
  const lines = subjects
    .map((s) => /^(feat|fix)(\([^)]*\))?!?:\s*(.+)$/.exec(s.trim()))
    .filter(Boolean)
    .map((m) => `- ${m[1] === "fix" ? "Fixed: " : ""}${m[3]}`);
  return lines.length > 0 ? [...new Set(lines)].join("\n") : "- Maintenance release.";
}
