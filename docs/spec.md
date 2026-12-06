# Don't Leave Yet: Jellyfin credits-scene plugin, revised spec (v2)

Name: "Don't Leave Yet". Repo and package id `dont-leave-yet`, C# namespace `Jellyfin.Plugin.DontLeaveYet`. Open source (GPLv3), target Jellyfin 12.x on .NET 10.
Research checked against Jellyfin server tags `v12.0` and `v12.4` (current stable, 2026-10-26), jellyfin-web `v12.4`, jellyfin-androidtv `master` (2026-12-03), Swiftfin `main` (2026-12-03), Intro Skipper `main` (2026-11-30), and TheIntroDB plugin `HEAD` (2026-12-05). Each claim below is marked **[verified]** (read in source or checked live) or **[unverified]**.

---

## 1. What changed from v1, and why

| v1 | v2 | Reason |
|---|---|---|
| Phase 1 syncs TMDB keywords into tags with a scheduled task | Phase 1 **reads** the tags Jellyfin already has. A direct TMDB fetch is only a fallback | Jellyfin's built-in TMDb provider already adds **every** TMDB keyword as a movie tag [verified, `TmdbMovieProvider.cs:264-273`], unless the admin enables `ExcludeTagsMovies`. `aftercreditsstinger` is probably already in most libraries. No API key needed |
| Tags are the visible output | Tags are only the data layer. The visible output is **auto-managed collections**, an opt-in **tagline banner**, and a **"skip-credits risk" report** | Tags render as small "Tags: …" text on the web details page and don't appear on Android TV or Swiftfin details pages (§3b) |
| Our Outro segment "overrides" other providers' Outros | It can't. The server doesn't merge segments. Outro handling now has three explicit strategies (§3a) | `MediaSegmentManager` stores each provider's segments separately and returns all of them [verified] |
| One "stinger" flag | Separate `mid` and `post` handling everywhere: tags, collections, segments, dataset | Users care about the difference. "Stay one more minute" and "stay to the very end" are different promises |
| Match cuts on runtime ±60s | Match on **seconds from end of file** first, with runtime ±60s as a sanity check and a PAL speed-up fix | The credits tail is usually identical across theatrical and extended cuts, while the runtime is not |
| Dataset seeded from contributions | Dataset seeded by **you**, using an offline scout tool where a human confirms each entry. It also records **verified "no scene"** entries | Cold start. Knowing a film has no scene is just as useful to show users |

---

## 2. Scope by milestone

### M1 — MVP "Should I stay?" (no timestamps needed)

Users see something on day one, on every client:

1. **Detection (data layer).** The plugin scans movies for the TMDB keyword tags `aftercreditsstinger` → `post` and `duringcreditsstinger` → `mid`. If tags are missing (`ExcludeTagsMovies` on, or a library without TMDb), it falls back to TMDB `/movie/{id}/keywords` using a user-supplied API key. Output: the per-movie state `{mid: bool, post: bool, source: tmdb|dataset}`.
2. **Friendly tags.** It adds `Mid-credits scene` and `Post-credits scene` (names configurable) so the existing **tag filter** in the web library view works [verified: `filterdialog.js` tag filters]. It never removes TMDB's own tags.
3. **Auto-managed collections** (the main visible feature). It creates and maintains the collections "Mid-credits scenes" and "Post-credits scenes" through `ICollectionManager.CreateCollectionAsync / AddToCollectionAsync / RemoveFromCollectionAsync` [verified: API exists in 12.4]. Collections are a first-class row and library on every client, so no client changes are needed. [unverified: exact presentation on Android TV and Swiftfin. Collections are standard there, but I haven't checked them visually.]
4. **Opt-in tagline banner.** It prepends a tagline such as "Stay for the post-credits scene" / "Mid- and post-credits scenes". The web details page shows `Taglines[0]` prominently [verified: `itemDetails/index.js:1003`], and Swiftfin shows the first tagline in the description block [verified: `ItemView+Description.swift:31`]. Android TV: no tagline rendering found in the app source [verified absence by grep, so it's likely not shown]. Caveats: it's a metadata edit (the original tagline is stored and restored on uninstall or disable), and a metadata refresh overwrites it, so it gets reapplied after the scan or refresh task. Off by default.
5. **Skip-credits risk report (config page).** A read-only scan using `IMediaSegmentManager.GetSegmentsAsync(item, [Outro], opts, filterByProvider: true)` [verified signature] lists movies flagged `mid`/`post` where some provider's Outro runs to within N seconds of the end of the file: "Skip-credits will jump past the scene in 23 movies." This makes the M2 problem visible before we fix it, and it's a strong portfolio screenshot.
6. **Spoiler-safe mode (on by default).** Every visible surface (tag, collection, tagline, chapter names) collapses to a single "Stay after the credits" label, so it doesn't reveal whether there's a mid scene, a post scene, both, or how many. Mid/post stay separate internally, and skip segments still stop at every scene. Turning it off shows the detailed "Mid-credits scene / Post-credits scene" labels.
7. Config page: tag names, collection on/off, tagline on/off and wording, TMDB fallback key, a "Run now" button. One scheduled task, "Don't Leave Yet: refresh credits-scene flags", with a daily default trigger, plus a run after library scan.

Explicitly **not** in M1: segments, web UI injection, timestamps.

### M2 — "Don't let skip-credits eat the scene" (needs local timestamps)

1. A local timestamp store (plugin DB or JSON in the plugin data dir) with the per-movie record in §4. Admins can enter a timestamp by hand in the config page: pick a movie, type mm:ss, done.
2. `IMediaSegmentProvider` "Don't Leave Yet" emits **Outro segments split around the scenes**:
   `[creditsStart → midStart]`, `[midEnd → postStart]`, `[postEnd → fileEnd]` (only the parts that exist and are ≥ 3 s, because web ignores prompts under 3 s and skips under 1 s [verified: `mediaSegmentManager.ts`]).
   Every client's "Skip" lands on the scene.
3. The Outro conflict strategy (§3a), shown in the config page.
4. **[unverified, spike]** Chapter markers: insert "Mid-credits scene" / "Post-credits scene" chapters through `IChapterManager.SaveChapters(item, chapters)` [verified: method exists]. That would put a "jump to scene" entry in the web Scenes section and chapter menus on every client, even with no skip settings. Risk: chapter re-extraction may overwrite it, and it must merge with embedded chapters. It ships only if the spike shows it survives a refresh.

### M3 — Shared dataset (read-only)

The plugin pulls `data/{tmdbId}.json` from a GitHub repo through jsDelivr (same repo as the plugin, under `data/`; e.g. `cdn.jsdelivr.net/gh/OWNER/REPO@main/data/{tmdbId}.json`), caches it, and merges local overrides on top. The dataset contains only self-collected timestamps (TMDB terms: we redistribute no TMDB data, and we key on TMDB IDs only).

### M4 — Contribution loop (no backend)

A "Submit" button on the config page opens a pre-filled GitHub issue/PR template with the JSON. CI validates it against a JSON Schema and checks for duplicates and plausibility (scene within the last 20% of runtime, end > start). A Cloudflare Workers + D1 API comes only if there are more than ~10 external submissions a month for two consecutive months.

### M5 — Ecosystem

Offer the dataset to TheIntroDB / Intro Skipper (see §3a strategy C), and expose a tiny read API or C# helper so the sibling **Franchise Paths** plugin can show mid/post badges.

---

## 3. Answers to the key technical questions

### (a) Can one segment provider shorten or override another provider's Outro? — **No.** [verified]

`Jellyfin.Server.Implementations/MediaSegments/MediaSegmentManager.cs` (v12.4):
- Each provider is called with `ExistingSegments` filtered to **its own** `SegmentProviderId` (MD5 of the provider name). It can only replace its own rows.
- `GetSegmentsAsync` returns the **combined set of all enabled providers'** segments, sorted by `StartTicks`. There's no priority, merging or dedup. `MediaSegmentProviderOrder` (per library) only sets the **run order**.
- The only admin control is per-library `DisabledMediaSegmentProviders`, which turns off **all** of a provider's segment types for that library, not just Outro.
- Segment extraction runs only from the scheduled task `TaskExtractMediaSegments` (default every 12 h) [verified: the only caller of `RunSegmentPluginProviders`].
- The REST API exposes only `GET /MediaSegments/{itemId}` [verified]. There's no public write endpoint, though plugins can call `IMediaSegmentManager.CreateSegmentAsync / DeleteSegmentAsync` in-process.
- Intro Skipper writes its segments **straight to the `MediaSegments` table** from its own analysis pipeline (`JellyfinSegmentStore.ReplaceSegmentsAsync`), not only through the provider callback, and it skips libraries where it's disabled [verified]. Intro Skipper and TheIntroDB both support movies [verified].

How clients handle overlapping Outros (our short one plus their long one):
- **Web** [verified, `mediaSegments.ts` / `mediaSegmentManager.ts`]: after you skip ours and land at `postStart`, the time is inside their Outro, at a different index. In *Ask to skip* mode (the default for Outro) the **Skip button appears again on top of the stinger**. In *Skip* mode it's usually ignored because playback "seeked into" the segment (`lastTime > StartTicks`), but that depends on timing.
- **Android TV** [verified for the playback-library path]: `TimedEvent.Block` fires only on `BlockActivation.Natural`, so seeking into their segment doesn't auto-skip. [unverified: the app's separate ask-to-skip UI path in `ui/playback/segment/`.]
- **Swiftfin** [unverified]: has `MediaSegmentObserver` and segment settings. I didn't trace its overlap behavior.

So overlapping segments only partly work. M2 offers three strategies, chosen per library on the config page:

- **A. "Don't Leave Yet owns movie credits" (recommended default).** The admin disables other segment providers for the *movie* library only. Don't Leave Yet emits the split Outros using `creditsStartSec` from the dataset or local data. The config page detects the conflict ("Intro Skipper is enabled for Movies and will cover 23 scenes") and links to the library settings. Clean, and it uses only public behavior. Cost: no Outro for movies without Don't Leave Yet data. Mitigation: for movies with no scene (`none` entries) or unknown movies, Don't Leave Yet can emit a full-length Outro from `creditsStartSec` when known.
- **B. "Trim others" (opt-in, experimental).** Subscribe to `ITaskManager.TaskCompleted` [verified: event exists] for `TaskExtractMediaSegments`, then for flagged movies delete and recreate other providers' Outro rows trimmed to end at `midStart`/`postStart`, keeping their provider ID. Fragile: the next extraction run sees changed rows and regenerates them, and Intro Skipper's own analysis rewrites its rows outside the task. It has to re-trim after every run, there's a window where the bug comes back, and it edits another plugin's data. Ship it behind a warning, or not at all.
- **C. Upstream (best long-term, good portfolio material).** (1) PR to TheIntroDB and Intro Skipper: "end the Outro at the stinger start when Don't Leave Yet data or TMDB flags exist", or have them consume the dataset. (2) Open a Jellyfin server discussion about segment precedence (e.g. a per-library "authoritative provider per segment type"). Both are worth filing during M2, and either one would make B unnecessary.

### (b) How do tags and segments show up in each client?

| | Tags | Tagline | Collections | Segments (skip UI) |
|---|---|---|---|---|
| Web 12.4 | Details page: one muted line, "Tags: a, b" (`renderTags`, links to filtered list) + library tag filter [verified] | `Taglines[0]` under the title [verified] | Yes (standard) | Ask-to-skip by default for Intro and Outro; per-type None/Ask/Skip in playback settings [verified] |
| Android TV (master) | Not shown on the details screen (no usage in `ui/`) [verified by grep] | Not found [verified by grep] | Yes (standard) [unverified visually] | Intro and Outro default to Ask to skip; types configurable [verified, `UserPreferences.kt:286`] |
| Swiftfin (main) | Editor and filter only. Not found on the item view [verified by grep] | First tagline in the description [verified] | Yes (standard) [unverified visually] | Has segment settings and a countdown label [verified that the files exist; behavior and App Store build parity unverified] |

### (c) Is a badge or notice possible without hacking the web UI?

- **No supported plugin hook into item pages or the player** exists in jellyfin-web 12.4. The only plugin UI surface is dashboard configuration pages (`apps/dashboard/features/plugins/api/configurationPage.ts`) [verified]. Server-wide Custom CSS exists, but CSS can't read per-item tags.
- Non-hack ways to get visibility: **collections** (every client), **tagline** (web + Swiftfin), **tag filter** (web), **chapters** (M2 spike, every client), and the **skip button itself landing on the scene** (M2).
- Hack routes (out of scope, maybe a later optional companion): the community "JavaScript Injector" / "File Transformation" plugins could add a real poster badge or an in-player toast in web only [unverified for 12.x]. Don't touch poster images, which would be destructive and get overwritten.

### (d) TMDB keyword IDs [verified on themoviedb.org, 2026-12-05]

- **179430 = `aftercreditsstinger`** → `post`
- **179431 = `duringcreditsstinger`** → `mid`

Match on the keyword **name** when reading Jellyfin tags (that's what the built-in provider stores), and on the **ID** when calling the TMDB API.

### (e) targetAbi and build requirements [verified]

- Jellyfin 12.0 shipped 2026-09-08, and 12.4 is current. The server targets `net10.0` with SDK `10.0.0` and `rollForward: latestMinor` (`global.json`).
- `targetAbi: "12.0.0.0"`. The loader accepts a plugin when `appVersion >= targetAbi` (`PluginManager.cs:755`). TheIntroDB ships exactly `targetAbi 12.0.0.0`, `framework net10.0`.
- NuGet: `Jellyfin.Controller` / `Jellyfin.Model` `12.0.0` … `12.4.0` are published. **Reference `12.0.0`** so you can't accidentally use APIs added after 12.0. Bump only when you need something newer (Intro Skipper references 12.4.0).
- `build.yaml`: `targetAbi: "12.0.0.0"`, `framework: "net10.0"`. JPRM handles net10.0 [inferred from TheIntroDB's build.yaml and releases, not tested].
- The official `jellyfin-plugin-template` is **stale** (still `10.11.0.0`, net9, Jellyfin.Controller 10.11.5). Start from it but bump all three.
- Watch out: server `master` is already `13.0.0`, so expect an ABI break later. Use CI to build against the newest 12.x NuGet weekly.

---

## 4. Dataset format (revised)

`data/{tmdbId}.json`:

```json
{
  "schema": 1,
  "tmdbId": 299534,
  "title": "Avengers: Endgame",
  "verdict": "scenes",                // "scenes" | "none" (verified no scene)
  "cuts": [
    {
      "runtimeSec": 10862,
      "label": "theatrical",
      "creditsStartSec": 10200,
      "scenes": [
        { "type": "mid", "startSec": 10390, "endSec": 10450,
          "fromEndSec": 472, "kind": "tease" },
        { "type": "post", "startSec": 10845, "endSec": 10858,
          "fromEndSec": 17, "kind": "gag" }
      ],
      "confirmations": 1,
      "source": "self"                // self | contributor
    }
  ],
  "updated": "2026-12-05"
}
```
(The values above are illustrative and haven't been checked against a real file.)

Matching a local file to a cut:
1. If the file's duration is within ±60 s of `runtimeSec`, use the absolute `startSec`.
2. Otherwise use **`fromEndSec`** (fileEnd − fromEndSec), since the credits tail usually survives a different cut.
3. PAL speed-up: if the duration ratio is ≈ 0.959 (25/23.976), scale all times by that ratio first.
4. If nothing plausible matches, show the flags but emit no segments, and say so in the report.

`verdict: "none"` lets the plugin say "No scene, safe to leave". That's useful to users, and TMDB doesn't express it reliably.

---

## 5. Seeding the dataset

**Target: 150 verified movies before announcing M3.** That covers the films most people check.

1. **Choose what to watch** (lists for prioritizing only; nothing copied into the dataset):
   - Your own library's TMDB-tagged movies (M1's report gives you this list for free).
   - The MCU and the wider superhero canon, Pixar, Illumination, and recent tentpoles.
   - **The public MCU API** (`mcuapi.up.railway.app`, repo AugustoMarcelo/mcuapi; the old Heroku URL is dead) [verified live]: 75 titles with `post_credit_scenes` (a **count**) and per-scene text descriptions. **Use it as a cross-check only.** The repo has **no license**, so we can't redistribute it, and it has no mid/post split and no timestamps. It also disagrees with what I remember in at least one case: Venom: The Last Dance shows `0`, but I believe it has both a mid-credits and a post-credits scene [not verified by watching]. Treat disagreements as entries to watch first.
2. **`dly-scout`, an offline helper (in `tools/` of the same repo, Python + ffmpeg, never in the plugin):**
   - Analyze only the last ~25% of the file.
   - Signals: `blackdetect` / scene-cut density, a credit-roll detector (high-contrast text on a dark background with steady vertical motion between frames), `silencedetect` plus VAD (voice returning after music-only credits), and the end of the roll as the cut back to full-frame picture.
   - Output: candidate `creditsStart`, `midStart/End`, `postStart/End` with confidence scores.
   - **Human confirm UI**: a small local web page with thumbnails and a 6-second clip around each candidate, with keys for accept / nudge ±1 s / reject / "no scene". It writes the dataset JSON directly.
   - Goal: under 60 s of human time per movie, so 150 movies ≈ 3 evenings.
3. **Quality**: `source: "self"`, `confirmations: 1`. CI rejects scenes outside the last 20% or overlapping `creditsStart`. Spot-check 10% a second time.
4. **Later**: contributions through M4 increase `confirmations`, and the plugin can prefer entries with ≥ 2 confirmations.

---

## 6. Milestones

| # | Deliverable | Exit criteria |
|---|---|---|
| M0 | Repo, template bumped to 12.0/net10, CI build + JPRM package, self-hosted `manifest.json` | Installs on 12.4 from your repo URL |
| M1 | Detection, friendly tags, **collections**, opt-in tagline, **skip-credits risk report** | On a fresh 12.4 server with TMDb metadata, collections appear on web and Android TV within one task run. Screenshots in the README |
| M1.5 | `dly-scout` + confirm UI. Seed 50 movies | 50 JSON files that pass schema CI |
| M2 | Local timestamps, split-Outro provider, strategy A + conflict detector. Chapter spike result. File upstream issues (strategy C) | On web/ATV/Swiftfin, pressing Skip at the credits lands on the mid scene, and again on the post scene. Demo GIF |
| M3 | jsDelivr dataset sync, 150 movies, cut matching (fromEnd + PAL) | Extended cuts of 5 test films match correctly |
| M4 | Submit button → GitHub template, schema CI | First external submission merged |
| M5 | Franchise Paths integration, upstream PR(s) | — |
| Later | Splash page in Preact (`site/` in the same repo), on GitHub Pages and the custom domain dontleaveyet.tjklint.com (CNAME) | Page live on both URLs |

---

## 7. Risks

| Risk | Likelihood | Mitigation |
|---|---|---|
| Other providers' Outros still cover the scene (no server-side override) | High | Strategy A with an in-UI conflict detector, B opt-in, C upstream. Be honest about it in the README |
| TMDB keyword tags are incomplete or wrong (TMDB is user-edited) | Medium | Present them as "TMDB says"; dataset entries override; `verdict: none` |
| Users have `ExcludeTagsMovies` on or a non-TMDb metadata setup | Low–Med | TMDB API fallback with the user's key |
| Tagline edits get clobbered by refreshes or confuse users | Medium | Off by default, reapplied after refresh, originals restored |
| Chapter writes get overwritten | Medium | Spike before committing; drop if fragile |
| Swiftfin / ATV store builds lag behind master | Medium | Test against store builds before claiming support |
| 13.0 ABI break (server master is already 13.0.0) | High (2027) | Weekly CI build against the newest NuGet, plus a separate branch per major version |
| Licensing: redistributing TMDB or MCU-API data | Low if disciplined | Dataset contains only self-collected timestamps; external lists only used for prioritizing |
| Cold start / no contributors | High | You seed 150 titles. The plugin is useful at M1 with zero dataset |
| Scout tool false positives | Medium | Human confirms every entry; scout output is never published unreviewed |

---

## 8. Open items to verify before M2
- Swiftfin overlap behavior and the Android TV app-level ask-to-skip path with two overlapping Outros (test on devices).
- Whether `IChapterManager.SaveChapters` output survives a metadata refresh and chapter-image extraction.
- How collections and taglines look on the Android TV and Swiftfin store builds.
- Whether JPRM packages net10.0 cleanly (expected yes).
