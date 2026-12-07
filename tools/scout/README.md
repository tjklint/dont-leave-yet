# dly-scout

Finds mid- and post-credits scenes in your own movie files, so you don't have to scrub through
the credits by hand. You check every result on a local review page before anything is shared.

It never uploads video. It reads the last quarter of each file with ffmpeg, and only the times you
confirm end up in the dataset.

## Needs

- Python 3.11+ with numpy (`pip install -r requirements.txt`)
- ffmpeg and ffprobe on your PATH
- Node 20+ to add the results to the dataset

## Use

From `tools/scout`:

```bash
# 1. Scan the movies Jellyfin (TMDB) flags as having a scene. About 2 minutes a movie.
export JELLYFIN_API_KEY=...          # Dashboard → API Keys
python3 -m dly_scout jellyfin --server http://localhost:8096 --path-map /media=/mnt/storage/media

# Or one file:
python3 -m dly_scout scan "The Marvels.mkv" --tmdb 609681 --title "The Marvels"

# 2. Check each result. Thumbnails and a 6-second clip around every time; fix anything wrong.
python3 -m dly_scout review

# 3. Add what you saved to the dataset, then open a PR.
node ../dataset/add.mjs --contributor <your-github-name> --data ../../data scout-out/*.submission.json
```

- `--path-map SERVER=LOCAL` rewrites paths when Jellyfin runs in Docker and sees the files somewhere else.
- `--all` scans every movie, not only flagged ones (useful for confirming "no scene").
- Movies already in the dataset, or already scanned, are skipped (`--rescan` to redo them).
- `--jobs` scans several at once. It defaults to 1: reading several 1080p files in parallel can
  knock USB drive enclosures offline.

On the review page: **Enter** saves, **N** saves as "no scene", **S** skips, **J/K** move between
movies. In a time box, **←/→** nudge by a second and **Shift+←/→** by a tenth.

## How it finds scenes

Every half second of the last quarter of the file, it measures:

- **Picture:** how dark the frame is, how plain the background is, and how much hard
  bright-on-dark edge there is (the strokes of lettering).
- **Sound (5.1 files):** how loud the center channel is next to the front left and right. Dialogue
  is mixed to the center; credits music is mostly left and right. So people talking is a scene,
  even a dark one, and footage with only music over it is a title sequence.

From that, each moment is a **credit card** (lettering on a plain background, including a rolling
crawl), **titles** (lettering or music-only footage), **black**, or **picture**.

- **Credits start:** the first run of credit cards at least 45 seconds long, extended back over a
  title sequence and any scene that sits right before it.
- **Mid-credits scene:** picture between two runs of credits, 8 seconds to 5 minutes long. Shorter
  picture, like photos inside the credits, doesn't count.
- **Post-credits scene:** picture that ends within 90 seconds of the end of the file (studio logos
  can follow it).

### How well it works

Tested on 13 movies (mostly Marvel, plus Ex Machina, Margin Call, Tetris and Big Buck Bunny). Seven
were checked by eye against the frames; the rest against where their scenes are known to be. It found 14 of the 15 scenes it could check, within a few seconds.
It missed Shang-Chi's mid-credits scene and proposed 5 extra "scenes", mostly scored endings
or epilogue cards. The credits start is usually right, but can be minutes early when a movie ends on a
long scored montage. That's why every result goes through the review page.

After changing `detect.py`, `python3 -m dly_scout redetect` re-runs detection on saved scans without
reading the video again.

```bash
python3 -m unittest discover -s tests -t .
```
