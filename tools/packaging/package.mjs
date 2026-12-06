// Packages a published build into the zip Jellyfin installs and updates manifest.json.
//
// Usage:
//   node tools/packaging/package.mjs --tag v0.2.0 --publish-dir <dir> --out <dir> \
//     [--changelog-file <file>] [--manifest manifest.json] [--repo owner/name]
//
// Writes <out>/dont-leave-yet_<version>.zip (DLL + meta.json) and updates the manifest with
// the zip's MD5 and its GitHub release download URL.
import { createHash } from "node:crypto";
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { spawnSync } from "node:child_process";
import { parseArgs } from "node:util";
import { addVersion, buildMeta, toPluginVersion } from "./manifest.mjs";

const { values: args } = parseArgs({
  options: {
    tag: { type: "string" },
    "publish-dir": { type: "string" },
    out: { type: "string", default: "dist" },
    "changelog-file": { type: "string" },
    manifest: { type: "string", default: "manifest.json" },
    repo: { type: "string", default: "tjklint/dont-leave-yet" },
  },
});

if (!args.tag || !args["publish-dir"]) {
  console.error("Need --tag and --publish-dir.");
  process.exit(2);
}

const plugin = JSON.parse(readFileSync(new URL("./plugin.json", import.meta.url), "utf8"));
const version = toPluginVersion(args.tag);
const changelog = args["changelog-file"] ? readFileSync(args["changelog-file"], "utf8").trim() : "- See the release notes on GitHub.";
const timestamp = new Date().toISOString().replace(/\.\d{3}Z$/, "Z");

const stage = mkdtempSync(join(tmpdir(), "dly-package-"));
for (const artifact of plugin.artifacts) {
  const src = join(args["publish-dir"], artifact);
  if (!existsSync(src)) throw new Error(`Missing ${src}. Run dotnet publish first.`);
  copyFileSync(src, join(stage, artifact));
}
writeFileSync(join(stage, "meta.json"), JSON.stringify(buildMeta(plugin, { version, changelog, timestamp }), null, 2) + "\n");

mkdirSync(args.out, { recursive: true });
const zipName = `dont-leave-yet_${version}.zip`;
const zipPath = resolve(args.out, zipName);
rmSync(zipPath, { force: true });
// -X: no extra file attributes, so the same input gives the same bytes.
const zip = spawnSync("zip", ["-X", "-j", zipPath, ...plugin.artifacts.map((a) => join(stage, a)), join(stage, "meta.json")], { stdio: "inherit" });
rmSync(stage, { recursive: true, force: true });
if (zip.status !== 0) throw new Error("zip failed");

const checksum = createHash("md5").update(readFileSync(zipPath)).digest("hex");
const tag = args.tag.startsWith("v") ? args.tag : `v${args.tag}`;
const entry = {
  version,
  changelog,
  targetAbi: plugin.targetAbi,
  sourceUrl: `https://github.com/${args.repo}/releases/download/${tag}/${zipName}`,
  checksum,
  timestamp,
};

const manifest = existsSync(args.manifest) ? JSON.parse(readFileSync(args.manifest, "utf8")) : [];
writeFileSync(args.manifest, JSON.stringify(addVersion(manifest, plugin, entry), null, 2) + "\n");
console.log(`${zipName} md5 ${checksum}; ${args.manifest} updated.`);
