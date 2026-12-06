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
- Runs at startup and once a day, or from **Run now** on the plugin's settings page.

TMDB missed one? Add the tag `aftercreditsstinger` (or `duringcreditsstinger`) to the movie in
Jellyfin's metadata editor and press **Run now**.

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
