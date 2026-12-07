"""Scan one file and write a .scout.json with candidates for the review page."""

from __future__ import annotations

import json
import re
from dataclasses import asdict, dataclass, field
from pathlib import Path

from .detect import detect
from .frames import Features, extract

SCOUT_VERSION = 1


@dataclass
class Movie:
    file: str
    tmdb_id: int
    title: str
    year: int | None = None
    flags: dict = field(default_factory=dict)  # what TMDB says: {"mid": bool, "post": bool}


def slug(movie: Movie) -> str:
    return str(movie.tmdb_id)


def scan(movie: Movie, out_dir: Path, tail_fraction: float = 0.25, log=print) -> Path:
    path = Path(movie.file)
    log(f"Scanning {movie.title}…")

    def progress(t: float, runtime: float) -> None:
        log(f"  {movie.title}: {t / runtime:.0%}")

    features, runtime = extract(path, tail_fraction, progress)
    out_dir.mkdir(parents=True, exist_ok=True)
    features.save(out_dir / f"{slug(movie)}.features.npz")
    return write_result(movie, features, runtime, out_dir, log)


def redetect(out_dir: Path, log=print) -> int:
    """Runs detection again on saved scans (after changing detect.py), keeping reviewed ones."""
    count = 0
    for path in sorted(out_dir.glob("*.scout.json")):
        data = json.loads(path.read_text())
        features_path = out_dir / path.name.replace(".scout.json", ".features.npz")
        if data.get("status") != "pending" or not features_path.exists():
            continue
        movie = Movie(data["file"], int(data["tmdbId"]), data["title"], data.get("year"), data.get("flags") or {})
        write_result(movie, Features.load(features_path), float(data["runtimeSec"]), out_dir, log)
        count += 1
    return count


def write_result(movie: Movie, features: Features, runtime: float, out_dir: Path, log=print) -> Path:
    result = detect(features, runtime)
    data = {
        "scoutVersion": SCOUT_VERSION,
        "status": "pending",
        **{k: v for k, v in asdict(movie).items() if k != "tmdb_id"},
        "tmdbId": movie.tmdb_id,
        "runtimeSec": round(runtime, 3),
        "creditsStartSec": None if result.credits_start is None else round(result.credits_start, 1),
        "creditsConfidence": result.credits_confidence,
        "scenes": [
            {"type": s.type, "startSec": round(s.start, 1), "endSec": round(s.end, 1), "confidence": s.confidence}
            for s in result.scenes
        ],
        "groups": [{"kind": g.kind, "startSec": round(g.start, 1), "endSec": round(g.end, 1)} for g in result.groups],
    }
    target = out_dir / f"{slug(movie)}.scout.json"
    target.write_text(json.dumps(data, indent=2) + "\n")
    found = ", ".join(f"{s.type} at {hms(s.start)}" for s in result.scenes) or "no scene"
    log(f"  {movie.title}: credits {hms(result.credits_start)}, {found}")
    return target


def hms(sec: float | None) -> str:
    if sec is None:
        return "?"
    sec = int(round(sec))
    return f"{sec // 3600}:{sec // 60 % 60:02d}:{sec % 60:02d}"


def parse_time(text: str) -> float:
    """'1:52:30', '52:30.5' or '3150' to seconds."""
    text = text.strip()
    if not re.fullmatch(r"\d+(:\d{1,2}){0,2}(\.\d+)?", text):
        raise ValueError(f"not a time: {text!r}")
    total = 0.0
    for part in text.split(":"):
        total = total * 60 + float(part)
    return total


def submission(scout: dict, credits_start: float | None, scenes: list[dict]) -> dict:
    """The dataset submission for a reviewed movie (same shape as the plugin's Share button)."""
    sub = {
        "schema": 1,
        "tmdbId": int(scout["tmdbId"]),
        "title": scout["title"].strip(),
        "runtimeSec": round(float(scout["runtimeSec"]), 1),
    }
    if credits_start is not None:
        sub["creditsStartSec"] = round(float(credits_start), 1)
    sub["scenes"] = [
        {"type": s["type"], "startSec": round(float(s["startSec"]), 1), "endSec": round(min(float(s["endSec"]), sub["runtimeSec"]), 1)}
        for s in sorted(scenes, key=lambda s: float(s["startSec"]))
    ]
    return sub
