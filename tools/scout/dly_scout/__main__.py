"""dly-scout: find credits scenes in your own movie files, then review them before they're shared.

  python3 -m dly_scout jellyfin --server http://localhost:8096 --path-map /media=/mnt/storage/media
  python3 -m dly_scout scan "Movie.mkv" --tmdb 609681 --title "The Marvels"
  python3 -m dly_scout review
  node ../dataset/add.mjs --contributor <you> --data ../../data scout-out/*.submission.json
"""

from __future__ import annotations

import argparse
import json
import os
import sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

from . import jellyfin
from .scout import Movie, scan

REPO_DATA = Path(__file__).resolve().parents[3] / "data"


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="dly-scout", description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", type=Path, default=Path("scout-out"), help="where scan results and reviews go (default ./scout-out)")
    sub = parser.add_subparsers(dest="command", required=True)

    s = sub.add_parser("scan", help="scan one movie file")
    s.add_argument("file", type=Path)
    s.add_argument("--tmdb", type=int, required=True, help="TMDB id")
    s.add_argument("--title", required=True)
    s.add_argument("--year", type=int)

    j = sub.add_parser("jellyfin", help="scan movies from a Jellyfin server")
    j.add_argument("--server", default="http://localhost:8096")
    j.add_argument("--key", default=os.environ.get("JELLYFIN_API_KEY"), help="API key (or set JELLYFIN_API_KEY)")
    j.add_argument("--path-map", action="append", default=[], metavar="SERVER=LOCAL",
                   help="rewrite file paths, e.g. /media=/mnt/storage/media (for Docker)")
    j.add_argument("--all", action="store_true", help="scan every movie, not only ones TMDB flags as having a scene")
    j.add_argument("--rescan", action="store_true", help="scan movies already in the dataset or already scanned")
    j.add_argument("--data", type=Path, default=REPO_DATA, help="dataset folder, to skip movies it already has")
    j.add_argument("--jobs", type=int, default=1, help="movies to scan at once (default 1; more can overload USB drives)")
    j.add_argument("--only", help="only movies whose title contains this text")

    sub.add_parser("redetect", help="run detection again on saved scans, without reading the video")

    r = sub.add_parser("review", help="open the review page")
    r.add_argument("--port", type=int, default=8765)
    r.add_argument("--no-browser", action="store_true")

    args = parser.parse_args(argv)

    if args.command == "scan":
        scan(Movie(str(args.file), args.tmdb, args.title, args.year), args.out)
        return 0

    if args.command == "jellyfin":
        if not args.key:
            parser.error("--key or JELLYFIN_API_KEY is required")
        path_map = [tuple(p.split("=", 1)) for p in args.path_map if "=" in p]
        found = jellyfin.movies(args.server, args.key, path_map, flagged_only=not args.all)
        if args.only:
            found = [m for m in found if args.only.lower() in m.title.lower()]
        todo = [m for m in found if args.rescan or not _done(m, args.out, args.data)]
        missing = [m for m in todo if not Path(m.file).exists()]
        for m in missing:
            print(f"Can't find {m.title} at {m.file} (use --path-map?)", file=sys.stderr)
        todo = [m for m in todo if m not in missing]
        print(f"{len(found)} movies, {len(todo)} to scan.")
        with ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
            for future in [pool.submit(scan, m, args.out) for m in todo]:
                try:
                    future.result()
                except Exception as e:  # keep going; one bad file shouldn't stop the batch
                    print(f"  failed: {e}", file=sys.stderr)
        print(f"Done. Next: python3 -m dly_scout --out {args.out} review")
        return 0

    if args.command == "redetect":
        from .scout import redetect
        print(f"Updated {redetect(args.out)} scans.")
        return 0

    from .review import serve
    serve(args.out, args.port, open_browser=not args.no_browser)
    return 0


def _done(movie: Movie, out: Path, data: Path) -> bool:
    if (data / f"{movie.tmdb_id}.json").exists():
        return True
    scout = out / f"{movie.tmdb_id}.scout.json"
    return scout.exists() and json.loads(scout.read_text()).get("scoutVersion") is not None


if __name__ == "__main__":
    sys.exit(main())
