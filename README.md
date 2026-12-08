<div align="center">

# DON'T LEAVE YET

**Skip-credits that stops at the mid- and post-credits scenes, for Jellyfin.**

<img src="docs/media/demo.gif" alt="The credits start, the skip button reads Skip to the post-credits scene, and pressing it lands on the post-credits scene" width="720">

![Jellyfin 12.x](https://img.shields.io/badge/Jellyfin-12.x-00a4dc?style=for-the-badge&logo=jellyfin&logoColor=white)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4?style=for-the-badge&logo=dotnet&logoColor=white)
![Works with Intro Skipper](https://img.shields.io/badge/Works%20with-Intro%20Skipper-3c3c3c?style=for-the-badge)
[![Downloads](https://img.shields.io/github/downloads/tjklint/dont-leave-yet/total?style=for-the-badge&logo=github&label=Downloads)](https://github.com/tjklint/dont-leave-yet/releases)
[![Sponsor](https://img.shields.io/badge/Sponsor-tjklint-ea4aaa?style=for-the-badge&logo=githubsponsors&logoColor=white)](https://github.com/sponsors/tjklint)

</div>

## What you get

- **Skip stops at each scene** instead of jumping to the end of the file.
- **Works with Intro Skipper.** It keeps finding the credits; its skip gets cut at each scene.
- **The skip button names the scene:** **Skip to the post-credits scene** instead of "Skip Outro" in the web player.
- **Spoiler-safe mode** if you'd rather not know: hides mid or post and how many, and the button just says "Skip credits".
- **Shared scene times,** downloaded for the movies you have. Share yours with one click.
- **A "Stay after the credits" collection,** from Jellyfin's existing TMDB tags.

<table>
  <tr>
    <td width="60%"><img src="docs/media/player-notice.png" alt="The Skip to the post-credits scene button during the credits"></td>
    <td rowspan="2"><img src="docs/media/settings-timestamps.png" alt="Entering scene times on the settings page, with the Share with everyone button"></td>
  </tr>
  <tr>
    <td><img src="docs/media/scout-review.png" alt="dly-scout's review page with thumbnails around the credits start and the post-credits scene"></td>
  </tr>
</table>

<sub>Screenshots: [Big Buck Bunny](https://peach.blender.org/), © Blender Foundation, CC BY 3.0.</sub>

## Install

Needs **Jellyfin 12.0+**. In *Dashboard → Plugins → Repositories*, add:

```
https://raw.githubusercontent.com/tjklint/dont-leave-yet/main/manifest.json
```

Install **Don't Leave Yet** from the catalog and restart.

## Scene times

Skip only stops at a scene when the plugin knows where it is. Times come from the settings page (yours always win) or the [shared list](data/). **Share with everyone** on the settings page sends yours to the list.

The button label only changes in Jellyfin Web. Skip uses Jellyfin's standard segments, so other apps should stop at the scene too, but they're untested.

## dly-scout

Finds scene times in your own movie files so you don't have to scrub through the credits. It reads the end of each movie (picture and 5.1 audio), proposes the credits start and each scene, and you confirm them on a local review page. Python + ffmpeg, in [`tools/scout`](tools/scout).

```bash
cd tools/scout
python3 -m dly_scout jellyfin --path-map /media=/your/media   # scan flagged movies
python3 -m dly_scout review                                   # confirm the times
```

## Contributing

Scene times help the most: share them from the settings page or with dly-scout. Bugs and ideas go in [issues](https://github.com/tjklint/dont-leave-yet/issues). Reports from Android TV and iOS are especially welcome: does Skip stop at the scene there?

## Develop

```bash
dotnet test -c Release
(cd tools/dataset && node --test)
(cd tools/scout && python3 -m unittest discover -s tests -t .)
```

Push a `v*` tag to release. Design notes are in the [spec](docs/spec.md).

## License

[GPL-3.0](LICENSE)
