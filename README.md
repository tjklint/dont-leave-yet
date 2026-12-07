<div align="center">

# DON'T LEAVE YET

**Skip-credits that stops at the mid- and post-credits scenes, for Jellyfin.**

<img src="docs/media/demo.gif" alt="Credits start, a 'Stay after the credits' notice appears, Skip to the scene is pressed and playback lands on the post-credits scene" width="720">

![Jellyfin 12.x](https://img.shields.io/badge/Jellyfin-12.x-00a4dc?style=for-the-badge&logo=jellyfin&logoColor=white)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?style=for-the-badge&logo=dotnet&logoColor=white)
![Works with Intro Skipper](https://img.shields.io/badge/Works%20with-Intro%20Skipper-3c3c3c?style=for-the-badge)
[![Downloads](https://img.shields.io/github/downloads/tjklint/dont-leave-yet/total?style=for-the-badge&logo=github&label=Downloads)](https://github.com/tjklint/dont-leave-yet/releases)
[![Sponsor](https://img.shields.io/badge/Sponsor-tjklint-ea4aaa?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://github.com/sponsors/tjklint)

</div>

## What you get

- **Skip stops at the scene.** The credits are split around each scene, so Skip lands on the mid-credits scene, then on the post-credits scene, instead of jumping to the end of the file.
- **Works with Intro Skipper, not instead of it.** Intro Skipper (or TheIntroDB) keeps finding the credits; this cuts its skip at each scene as apps load it. Its own data is never edited.
- **The web player tells you.** "Stay after the credits" when the credits start, and the button reads **Skip to the scene** instead of "Skip Outro".
- **Spoiler-safe by default.** It never says whether a scene is mid- or post-credits, or how many there are. Turn that off for detailed labels.
- **Shared scene times.** Type times in once and share them with one click; the plugin downloads everyone else's for the movies you have, matched to your cut (extended editions and PAL speedups included).
- **A "Stay after the credits" collection and tag,** from the TMDB keywords Jellyfin already saves. No API key needed.

<table>
  <tr>
    <td width="50%"><img src="docs/media/player-notice.png" alt="The notice and the Skip to the scene button during the credits"></td>
    <td width="50%"><img src="docs/media/scout-review.png" alt="dly-scout's review page with thumbnails around the credits start and the post-credits scene"></td>
  </tr>
  <tr>
    <td><img src="docs/media/settings-timestamps.png" alt="Entering scene times on the settings page, with the Share with everyone button"></td>
    <td><img src="docs/media/skip-check.png" alt="The skip-credits check listing movies where the skip still jumps past the scene"></td>
  </tr>
</table>

<sub>Screenshots use [Big Buck Bunny](https://peach.blender.org/) (© Blender Foundation, CC BY 3.0).</sub>

## Install

Needs **Jellyfin 12.0+**. In *Dashboard → Plugins → Repositories*, add:

```
https://raw.githubusercontent.com/tjklint/dont-leave-yet/main/manifest.json
```

Install **Don't Leave Yet** from the catalog (under Movies & Shows) and restart. Updates show up in the same place. Or unzip the DLL from a [release](https://github.com/tjklint/dont-leave-yet/releases) into `<config>/plugins/DontLeaveYet/` and restart.

## Use

It works out of the box: flagged movies get the tag and collection on the first run (at startup, daily, or **Run now**), and shared scene times download for the movies you have.

**Scene times** are what make Skip stop at a scene. A movie gets them from, in order:

1. Times you type in on the settings page (*Scene timestamps*). These always win.
2. The [shared list](data/), downloaded automatically.

Without times, the movie is still flagged and labelled, but another plugin's skip can jump past the scene. The web player then says **Skip (misses the scene)**, and the **Skip-credits check** on the settings page lists those movies.

**Other skip plugins:** leave Intro Skipper on. *Make other plugins' skip stop at the scene* (on by default) cuts every plugin's credits segment at known scenes as apps load them, and joins overlapping segments so Skip shows once. Turn it off and their segments come back untouched.

**The web player notice** works in Jellyfin Web (browser and desktop app). Jellyfin has no plugin hook for the player, so the plugin adds one small script to the web client's page; turn it off under *Web player*. The skip segments themselves are standard, so the Android TV and iOS apps should stop at the scene too, but so far that's only been tested in Jellyfin Web.

**Labels:** a *Stay after the credits* tag and collection, or separate *Mid-credits scene* / *Post-credits scene* labels with spoiler-safe mode off. An optional tagline banner (off by default) puts the label in front of the movie's tagline on web and Swiftfin. TMDB missed one? Add the tag `aftercreditsstinger` or `duringcreditsstinger` to the movie and press **Run now**. If your TMDb plugin excludes tags, add a TMDB API key in the settings instead.

## Share scene times

Press **Share with everyone** under a movie's times. It opens a pre-filled GitHub issue; submit it, and a bot checks the times and adds them to the shared list within a minute, live for everyone within a few hours. Times that disagree with what's saved wait for a maintainer.

### Find them automatically with dly-scout

[`dly-scout`](tools/scout) reads the end of your own movie files and proposes the credits start and every scene, so you don't have to scrub through the credits. It looks at the picture (lettering, plain backgrounds) and the 5.1 audio: dialogue sits in the center channel and credits music doesn't, which separates a dark scene from the credits. A local review page shows thumbnails and a 6-second clip at each time; nothing is shared until you confirm it.

```bash
cd tools/scout
python3 -m dly_scout jellyfin --path-map /media=/mnt/storage/media   # scans flagged movies, ~2.5 min each
python3 -m dly_scout review                                         # confirm or nudge each time
node ../dataset/add.mjs --contributor <you> --data ../../data scout-out/*.submission.json
```

## Develop

.NET 10 SDK, Node 20+, Python 3.11+ with numpy, and ffmpeg.

```bash
dotnet build -c Release && dotnet test -c Release        # the plugin
(cd tools/dataset && node --test)                        # dataset checks and the submission bot
(cd tools/scout && python3 -m unittest discover -s tests -t .)
```

Push a tag like `v0.5.0` to release: the `release` workflow tests, builds, attaches the zip to a GitHub release and adds the version to `manifest.json`, with a changelog from the `feat:` and `fix:` commits. The [spec](docs/spec.md) has the design notes and verified Jellyfin 12.x behaviour.

## Contributing

Scene times are the most useful contribution: share them from the plugin or with dly-scout. Bugs and ideas go in [issues](https://github.com/tjklint/dont-leave-yet/issues), and especially reports from Android TV and iOS: does Skip stop at the scene there?

## Sponsors

If Don't Leave Yet saved you from missing a scene, you can [sponsor me on GitHub](https://github.com/sponsors/tjklint). ❤️

## License

[GPL-3.0](LICENSE)
