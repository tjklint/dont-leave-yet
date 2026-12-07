# Don't Leave Yet

A Jellyfin plugin for movies with a mid-credits or post-credits scene. It tells you to stay, and it
makes the skip-credits button stop at the scene instead of jumping past it.

![Credits start, a "Stay after the credits" notice appears, Skip to the scene lands on the post-credits scene](docs/media/demo.gif)

- **Skip stops at the scene.** It uses Jellyfin's standard skip segments, so the Android TV and
  iOS apps should behave like the web player (tested in Jellyfin Web so far). It keeps working
  with Intro Skipper: Intro Skipper finds the credits, and this makes its skip stop at each scene.
- **The web player says so:** "Stay after the credits" when the credits start, and the button
  reads **Skip to the scene** instead of "Skip Outro".
- **Spoiler-safe by default:** never says whether it's mid- or post-credits, or how many.
- **Scene times are shared:** times you enter can be shared with one click, and the plugin
  downloads everyone else's for the movies you have.

Targets Jellyfin 12.x (.NET 10). [Install](#install) from the plugin repository.

<sub>Screenshots use [Big Buck Bunny](https://peach.blender.org/) (© Blender Foundation, CC BY 3.0).</sub>

## Labels and collections

- Reads the TMDB keyword tags Jellyfin already saves on movies (`aftercreditsstinger`,
  `duringcreditsstinger`). No API key needed.
- Adds a **"Stay after the credits"** tag and keeps a **"Stay after the credits"** collection.
  Collections show up on every Jellyfin app.
- **Spoiler-safe by default:** one label for every flagged movie, so it never says whether the
  scene is mid- or post-credits, or how many there are. Turn it off for separate labels.
- Optional **tagline banner** (off by default): puts the label in front of the movie's tagline,
  e.g. "Stay after the credits · Heroes aren't born.", which shows under the title on web and
  Swiftfin. Turning it off restores the original tagline.
- **Skip-credits check** on the settings page lists movies where another plugin's skip-credits
  segment jumps past the scene.
- Runs at startup and once a day, or from **Run now** on the plugin's settings page.

No keyword tags (for example "Exclude tags" is on in the TMDb plugin)? Add a TMDB API key in the
plugin settings and it looks movies up directly, caching each answer for 30 days.

TMDB missed one? Add the tag `aftercreditsstinger` (or `duringcreditsstinger`) to the movie in
Jellyfin's metadata editor and press **Run now**.

## Skip-credits that stops at the scene

Enter scene timestamps on the settings page (credits start, mid- and post-credits scene times).
The plugin then provides **Outro segments that end right before each scene**, so the Skip
button in every Jellyfin app (web, Android TV, Swiftfin) lands on the scene instead of past it.

### Works with Intro Skipper

Keep Intro Skipper (or TheIntroDB) on. It finds where the credits start; Don't Leave Yet makes
its skip stop at the scene. When a player loads a movie's skip segments, every Outro is cut
around the known scenes, and overlapping Outros from two plugins become one so Skip shows once.
Intro Skipper's stored segments are never edited, so turning off "Make other plugins' skip stop
at the scene" puts everything back.

This needs scene times (typed in or from the shared list). For movies that are only flagged by
TMDB, Intro Skipper's skip can still jump past the scene; the web player warns with
"Skip (misses the scene)", and the Skip-credits check on the settings page lists them.

## In the web player

![The notice and the Skip to the scene button during Big Buck Bunny's credits](docs/media/player-notice.png)

When the credits start in a movie with a scene, the web player shows a short notice ("Stay after the credits") and the skip button says **Skip to the scene** instead of "Skip Outro". If the skip would still jump past the scene (a movie with no scene times yet), the button says **Skip (misses the scene)** instead.

This only works in Jellyfin Web (the browser and the desktop app). Jellyfin has no plugin hook for the player, so the plugin adds a small script to the web client's page; turn it off under **Web player** in the plugin settings. The Android TV and iOS apps still get the skip button that stops at the scene, just without the notice.

## Shared scene times

`data/` holds credits-scene timestamps anyone can use, one file per movie (`data/{tmdbId}.json`,
plus `data/index.json`). It contains only timestamps people measured themselves.

Sharing takes one click: the plugin's **Share** button opens a pre-filled issue, and a bot checks
it and adds it within a minute. Nobody has to copy anything by hand.

To find times without scrubbing through the credits, run [`dly-scout`](tools/scout) on your own
files. It reads the end of each movie (picture and 5.1 audio), proposes the credits start and any
scenes, and shows them on a local review page with thumbnails and short clips. Only what you
confirm gets added.

![dly-scout review page: thumbnails around the credits start and the post-credits scene](docs/media/scout-review.png)

- New movie, new cut, or times that match what's saved: added straight away.
- Times that disagree with what's saved: labelled `needs-review`. The owner adds `accept` to
  take the new times, or closes the issue to keep the old ones.

Tooling lives in `tools/dataset` (plain Node, no dependencies): `node --test` runs the tests and
`node check-data.mjs ../../data` checks every file.

## Install

Needs Jellyfin 12.0 or newer.

1. In Jellyfin, go to **Dashboard → Plugins → Repositories** (the gear or **+**), add:
   - Name: `Don't Leave Yet`
   - URL: `https://raw.githubusercontent.com/tjklint/dont-leave-yet/main/manifest.json`
2. Go to **Catalog**, find **Don't Leave Yet** under Movies & Shows, and install it.
3. Restart Jellyfin.

Updates show up in the same place.

### Releasing

Push a tag like `v0.3.0`. The `release` workflow tests and builds the plugin, attaches the zip
to a GitHub release and adds the version to `manifest.json`. The changelog comes from the
`feat:` and `fix:` commits since the last tag.

## Docs

- [Spec](docs/spec.md): scope, verified Jellyfin 12.x behavior, dataset plan, milestones.

## License

GPL-3.0. See [LICENSE](LICENSE).
