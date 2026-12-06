import { test } from "node:test";
import assert from "node:assert/strict";
import { addVersion, buildMeta, changelogFrom, toPluginVersion } from "./manifest.mjs";

const plugin = {
  guid: "5377b893-ce2d-4ea7-b4bf-9f91593173e6",
  name: "Don't Leave Yet",
  overview: "o",
  description: "d",
  owner: "tjklint",
  category: "MoviesAndShows",
  targetAbi: "12.0.0.0",
  artifacts: ["Jellyfin.Plugin.DontLeaveYet.dll"],
};
const v = (version) => ({ version, changelog: "-", targetAbi: "12.0.0.0", sourceUrl: "u", checksum: "c", timestamp: "t" });

test("tags become four-part versions", () => {
  assert.equal(toPluginVersion("v0.2.0"), "0.2.0.0");
  assert.equal(toPluginVersion("1.2.3.4"), "1.2.3.4");
  assert.throws(() => toPluginVersion("latest"));
});

test("first release creates the plugin entry", () => {
  const m = addVersion([], plugin, v("0.2.0.0"));
  assert.equal(m.length, 1);
  assert.equal(m[0].guid, plugin.guid);
  assert.equal(m[0].category, "MoviesAndShows");
  assert.deepEqual(m[0].versions.map((x) => x.version), ["0.2.0.0"]);
  assert.equal(Object.keys(m[0]).at(-1), "versions");
});

test("newer versions go first and re-releases replace", () => {
  let m = addVersion([], plugin, v("0.2.0.0"));
  m = addVersion(m, plugin, v("0.10.0.0"));
  m = addVersion(m, plugin, v("0.3.0.0"));
  m = addVersion(m, plugin, { ...v("0.3.0.0"), checksum: "new" });
  assert.deepEqual(m[0].versions.map((x) => x.version), ["0.10.0.0", "0.3.0.0", "0.2.0.0"]);
  assert.equal(m[0].versions[1].checksum, "new");
});

test("other plugins in the manifest are kept", () => {
  const other = { guid: "x", name: "Other", versions: [v("1.0.0.0")] };
  const m = addVersion([other], plugin, v("0.2.0.0"));
  assert.equal(m.length, 2);
  assert.deepEqual(m[0], other);
});

test("meta.json has what Jellyfin reads", () => {
  const meta = buildMeta(plugin, { version: "0.2.0.0", changelog: "c", timestamp: "2026-12-06T00:00:00Z" });
  assert.equal(meta.guid, plugin.guid);
  assert.equal(meta.targetAbi, "12.0.0.0");
  assert.equal(meta.version, "0.2.0.0");
});

test("changelog keeps only feat and fix", () => {
  assert.equal(
    changelogFrom(["feat(share): add Share button", "ci: tweak", "fix(risk): stop flagging our own outro", "Merge pull request #3", "feat(share): add Share button"]),
    "- add Share button\n- Fixed: stop flagging our own outro",
  );
  assert.equal(changelogFrom(["chore: x"]), "- Maintenance release.");
});
