# Don't Leave Yet

A Jellyfin plugin that tells you when a movie has a mid-credits or post-credits scene,
and (soon) makes the skip-credits button land on the scene instead of jumping past it.

> Work in progress. Targets Jellyfin 12.x (.NET 10).

## What works today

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

Jellyfin shows every segment provider's segments side by side and can't let one provider
shorten another's. If another plugin (Intro Skipper, TheIntroDB) also marks credits, its
segment can still cover the scene. For movie libraries, turn the other provider off under
Library → Media segment providers, or use the Skip-credits check to see which movies are affected.

## Install (manual, for now)

```bash
dotnet publish src/Jellyfin.Plugin.DontLeaveYet -c Release -o out
mkdir -p <jellyfin-config>/plugins/DontLeaveYet_0.1.0.0
cp out/Jellyfin.Plugin.DontLeaveYet.dll <jellyfin-config>/plugins/DontLeaveYet_0.1.0.0/
```

Restart Jellyfin. A plugin repository URL is coming.

## Docs

- [Spec](docs/spec.md): scope, verified Jellyfin 12.x behavior, dataset plan, milestones.

## License

GPL-3.0. See [LICENSE](LICENSE).
