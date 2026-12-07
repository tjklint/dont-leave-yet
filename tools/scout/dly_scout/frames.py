"""Decode the end of a movie with ffmpeg and turn each sampled frame into a few numbers."""

from __future__ import annotations

import json
import subprocess
from dataclasses import dataclass
from pathlib import Path

import numpy as np

WIDTH, HEIGHT = 320, 180
FPS = 2.0

# Grey levels on 0..255.
DARK = 40
BRIGHT = 150
EDGE = 80
FLAT = 12


@dataclass
class Features:
    """Per-frame measurements of the analysed tail of the file."""

    times: np.ndarray  # seconds from the start of the file
    dark: np.ndarray  # share of near-black pixels
    level: np.ndarray  # median grey level (0..255)
    flat: np.ndarray  # share of pixels close to the median: a plain background
    text: np.ndarray  # share of hard bright-on-dark edges: the strokes of lettering
    detail: np.ndarray  # share of softer edges, for small grey lettering
    change: np.ndarray  # mean difference from the previous frame (cuts are big)
    # Audio, for 5.1 files (NaN otherwise): loudness of the center channel, where dialogue lives,
    # and of the front left/right, where credits music lives.
    center: np.ndarray | None = None
    sides: np.ndarray | None = None

    def __post_init__(self) -> None:
        if self.center is None:
            self.center = np.full(len(self.times), np.nan)
        if self.sides is None:
            self.sides = np.full(len(self.times), np.nan)

    @property
    def has_audio(self) -> bool:
        return bool(np.isfinite(self.center).any())

    def save(self, path: Path) -> None:
        np.savez_compressed(path, **{k: getattr(self, k) for k in self.__dataclass_fields__})

    @classmethod
    def load(cls, path: Path) -> "Features":
        data = np.load(path)
        return cls(**{k: data[k] for k in cls.__dataclass_fields__ if k in data})

    def __len__(self) -> int:
        return len(self.times)


def audio_channels(path: Path) -> int:
    out = subprocess.run(
        ["ffprobe", "-v", "error", "-select_streams", "a:0", "-show_entries", "stream=channels", "-of", "json", str(path)],
        check=True, capture_output=True, text=True,
    ).stdout
    streams = json.loads(out).get("streams") or [{}]
    return int(streams[0].get("channels") or 0)


AUDIO_RATE = 4000


def audio_levels(path: Path, start_sec: float, times: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """Center and front left/right loudness at each frame time. NaN when the file isn't 5.1."""
    nan = np.full(len(times), np.nan)
    if len(times) == 0 or audio_channels(path) < 6:
        return nan, nan.copy()
    cmd = [
        "ffmpeg", "-v", "error", "-nostdin", "-ss", f"{start_sec:.3f}", "-i", str(path), "-map", "0:a:0", "-vn", "-sn",
        "-af", f"pan=stereo|c0=FC|c1=0.5*FL+0.5*FR,aresample={AUDIO_RATE}", "-f", "s16le", "-ac", "2", "-",
    ]
    raw = subprocess.run(cmd, check=True, capture_output=True).stdout
    pcm = np.frombuffer(raw, dtype=np.int16).reshape(-1, 2).astype(np.float64)
    win = int(AUDIO_RATE / FPS)
    center, sides = nan.copy(), nan.copy()
    for i, t in enumerate(times):
        a = int((t - start_sec) * AUDIO_RATE)
        chunk = pcm[a:a + win]
        if len(chunk):
            center[i] = np.sqrt((chunk[:, 0] ** 2).mean())
            sides[i] = np.sqrt((chunk[:, 1] ** 2).mean())
    return center, sides


def runtime_sec(path: Path) -> float:
    out = subprocess.run(
        ["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "json", str(path)],
        check=True, capture_output=True, text=True,
    ).stdout
    return float(json.loads(out)["format"]["duration"])


def decode(path: Path, start_sec: float):
    """Yields (time, grey frame) for the file from start_sec to the end, FPS frames a second."""
    cmd = [
        "ffmpeg", "-v", "error", "-nostdin", "-threads", "0",
        "-ss", f"{start_sec:.3f}", "-i", str(path),
        "-map", "0:v:0", "-an", "-sn",
        "-vf", f"fps={FPS},scale={WIDTH}:{HEIGHT}:flags=area,format=gray",
        "-f", "rawvideo", "-",
    ]
    size = WIDTH * HEIGHT
    with subprocess.Popen(cmd, stdout=subprocess.PIPE) as proc:
        assert proc.stdout is not None
        i = 0
        while True:
            buf = proc.stdout.read(size)
            if len(buf) < size:
                break
            yield start_sec + i / FPS, np.frombuffer(buf, dtype=np.uint8).reshape(HEIGHT, WIDTH)
            i += 1
        proc.wait()
        if proc.returncode not in (0, None):
            raise RuntimeError(f"ffmpeg failed on {path}")


def measure(frame: np.ndarray, prev: np.ndarray | None) -> tuple[float, float, float, float, float, float]:
    f = frame.astype(np.int16)
    dark = float((f < DARK).mean())
    level = float(np.median(f))
    flat = float((np.abs(f - level) < FLAT).mean())
    dx = np.abs(np.diff(f, axis=1))
    top = np.maximum(f[:, 1:], f[:, :-1])
    text = float(((dx > EDGE) & (top > BRIGHT)).mean())
    detail = float(((dx > 30) & (top > 70)).mean())
    change = 0.0 if prev is None else float(np.abs(f - prev.astype(np.int16)).mean())
    return dark, level, flat, text, detail, change


def from_frames(times, frames) -> Features:
    """Features from already-decoded frames."""
    rows = []
    prev = None
    for t, frame in zip(times, frames):
        rows.append((t, *measure(frame, prev)))
        prev = frame
    arr = np.array(rows, dtype=np.float64).reshape(-1, 7)
    return Features(*(arr[:, i] for i in range(7)))


def extract(path: Path, tail_fraction: float = 0.25, progress=None) -> tuple[Features, float]:
    """Measures the last tail_fraction of the file. Returns the features and the file runtime."""
    runtime = runtime_sec(path)
    start = runtime * (1 - tail_fraction)
    rows = []
    prev = None
    for t, frame in decode(path, start):
        rows.append((t, *measure(frame, prev)))
        prev = frame
        if progress and len(rows) % 120 == 0:
            progress(t, runtime)
    arr = np.array(rows, dtype=np.float64).reshape(-1, 7)
    features = Features(*(arr[:, i] for i in range(7)))
    features.center, features.sides = audio_levels(path, start, features.times)
    return features, runtime
