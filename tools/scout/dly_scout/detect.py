"""Find the credits and the scenes inside or after them, from per-frame features.

Everything here is plain numpy on the arrays from frames.py, so it can be tested without video.
Every result is a *candidate*: a person confirms it before anything is published.

How it reads the end of a movie:

* Each frame is black, a credit card (lettering on a plain background), plain dark,
  lettering over artwork, or picture.
* Runs of non-picture frames become groups. Short bursts of picture inside them (a photo in the
  credits) don't split a group.
* The credits start at the first group with lots of credit cards, extended backwards over
  title sequences and scenes that sit right before it.
* A stretch of picture between two credit groups is a mid-credits scene; one after the last
  credit group, running to the end, is a post-credits scene.
"""

from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np

from .frames import FPS, Features

BLACK, PICTURE, CARD, PLAIN, LETTERS, SCORE = range(6)
NAMES = {BLACK: "black", PICTURE: "picture", CARD: "card", PLAIN: "plain", LETTERS: "letters", SCORE: "score"}

MIN_SCENE = 8.0  # shorter picture inside credits is a photo, not a scene
MAX_SCENE = 300.0
MIN_GROUP = 15.0
MIN_ANCHOR = 45.0  # real credits run for minutes; a shorter block of text is a sign or a screen
POST_GAP = 90.0  # a scene ending this close to the end of the file is post-credits (logos may follow)


@dataclass
class Scene:
    type: str  # "mid" or "post"
    start: float
    end: float
    confidence: float


@dataclass
class Group:
    start: float
    end: float
    kind: str  # "credits" (cards), "titles" (lettering over artwork) or "filler" (black / plain)

    @property
    def length(self) -> float:
        return self.end - self.start


@dataclass
class Result:
    credits_start: float | None
    credits_confidence: float
    scenes: list[Scene] = field(default_factory=list)
    groups: list[Group] = field(default_factory=list)

    def verdict(self) -> str:
        return "scenes" if self.scenes else "none"


def classify(f: Features) -> np.ndarray:
    """One label per frame, smoothed so a stray frame doesn't split a run."""
    labels = np.full(len(f.times), PICTURE, dtype=np.int8)
    lettering = f.text > 0.004
    plain = f.flat > 0.6
    labels[lettering] = LETTERS
    labels[plain & (f.level <= 3)] = PLAIN  # true black only; night scenes sit around 5-20
    labels[lettering & plain] = CARD
    # Small grey lettering on true black (dark scenes are never quite 0), like Ex Machina's.
    labels[(f.flat > 0.8) & (f.level <= 2) & (f.detail > 0.004)] = CARD
    labels[(f.dark > 0.97) & (f.text < 0.001)] = BLACK

    if f.has_audio:
        # In 5.1 mixes dialogue sits in the center channel; credits music sits left and right.
        center = np.nan_to_num(f.center)
        sides = np.nan_to_num(f.sides)
        speech = _window_mean(((center > 80) & (center > 2 * sides)).astype(float), int(6 * FPS))
        music = _window_mean(((sides > 150) & (center < 1.3 * sides)).astype(float), int(6 * FPS))
        # People talking is a scene, however dark it is. (Not over credit cards: that's a song.)
        labels[(speech > 0.3) & (labels != CARD)] = PICTURE
        # Footage with only music over it: a title sequence, or a scored ending. Which one is
        # decided per group, by whether names appear in it.
        labels[(labels == PICTURE) & (music > 0.7) & (speech < 0.05)] = SCORE

    return _majority(labels, int(5 * FPS) | 1)


def runs(labels: np.ndarray, times: np.ndarray) -> list[tuple[int, float, float]]:
    """(label, start, end) for each stretch of one label."""
    out = []
    start = 0
    for i in range(1, len(labels) + 1):
        if i == len(labels) or labels[i] != labels[start]:
            out.append((int(labels[start]), float(times[start]), float(times[i - 1] + 1 / FPS)))
            start = i
    return out


def segments(labels: np.ndarray, times: np.ndarray) -> list[Group | tuple[float, float]]:
    """Alternating groups and picture stretches (start, end)."""
    rs = runs(labels, times)
    items: list[list] = []  # [is_group, start, end, {label: seconds}]
    for label, s, e in rs:
        is_group = label != PICTURE
        if items and (items[-1][0] == is_group):
            items[-1][2] = e
            items[-1][3][label] = items[-1][3].get(label, 0) + e - s
        else:
            items.append([is_group, s, e, {label: e - s}])

    # Absorb short picture between two groups.
    merged: list[list] = []
    for item in items:
        if merged and item[0] and len(merged) >= 2 and not merged[-1][0] and merged[-1][2] - merged[-1][1] < MIN_SCENE:
            pic = merged.pop()
            group = merged[-1]
            group[2] = item[2]
            for k, v in list(pic[3].items()) + list(item[3].items()):
                group[3][k] = group[3].get(k, 0) + v
        else:
            merged.append(item)

    typed: list[Group | tuple[float, float]] = []
    for is_group, s, e, secs in merged:
        if not is_group:
            typed.append((s, e))
            continue
        total = max(e - s, 1e-6)
        cards = secs.get(CARD, 0) / total
        letters = (secs.get(LETTERS, 0) + secs.get(CARD, 0)) / total
        score = secs.get(SCORE, 0) / total
        if cards >= 0.25 and total >= MIN_GROUP:
            kind = "credits"
        elif total >= MIN_GROUP and (letters >= 0.4 or (letters >= 0.1 and letters + score >= 0.6)):
            kind = "titles"
        else:
            kind = "filler"
        typed.append(Group(s, e, kind))

    # A short burst of lettering inside a scene (a sign, a bright screen) is part of the scene.
    out: list[Group | tuple[float, float]] = []
    for it in typed:
        if (isinstance(it, Group) and it.kind in ("titles", "filler") and it.length < 30
                and out and not isinstance(out[-1], Group)):
            out[-1] = (out[-1][0], it.end)
            continue
        if not isinstance(it, Group) and out and not isinstance(out[-1], Group) :
            out[-1] = (out[-1][0], it[1])
            continue
        out.append(it)

    # Long plain-dark stretches next to credits are credits with small lettering.
    for i, it in enumerate(out):
        if isinstance(it, Group) and it.kind == "filler" and it.length >= 30:
            neighbours = [out[j] for j in (i - 1, i - 2, i + 1, i + 2) if 0 <= j < len(out)]
            if any(isinstance(n, Group) and n.kind == "credits" for n in neighbours):
                it.kind = "credits"

    return out


def detect(f: Features, runtime: float) -> Result:
    labels = classify(f)
    items = segments(labels, f.times)
    groups = [g for g in items if isinstance(g, Group)]

    # Anchor on the first credit cards. Without any, fall back to the last long run of lettering
    # (credits over artwork, like Big Buck Bunny's).
    first = next((i for i, it in enumerate(items) if isinstance(it, Group) and it.kind == "credits"
                  and it.length >= MIN_ANCHOR), None)
    if first is None:
        first = next((i for i in range(len(items) - 1, -1, -1)
                      if isinstance(items[i], Group) and items[i].kind == "titles" and items[i].length >= 60), None)
    if first is None:
        return Result(None, 0.0, groups=groups)

    # Walk back from the first credit cards over titles, filler and scenes that sit right before them.
    k = first
    while k > 0:
        prev = items[k - 1]
        if isinstance(prev, Group):
            if prev.kind != "filler" or prev.length <= 12:
                k -= 1
                continue
            break
        length = prev[1] - prev[0]
        before = items[k - 2] if k >= 2 else None
        if (MIN_SCENE <= length <= MAX_SCENE and isinstance(before, Group)
                and (before.kind == "credits" or (before.kind == "titles" and before.length >= 60))):
            k -= 2
            continue
        break
    while isinstance(items[k], Group) and items[k].kind == "filler" and k < first:
        k += 1  # don't start the credits on a fade to black
    credits_start = items[k].start if isinstance(items[k], Group) else items[k][0]

    text_groups = [i for i, it in enumerate(items) if i >= k and isinstance(it, Group) and it.kind != "filler"]
    last_text = text_groups[-1]

    scenes: list[Scene] = []
    for i in range(k, len(items)):
        it = items[i]
        if isinstance(it, Group):
            continue
        s, e = it
        length = e - s
        if i < last_text and _lettering(f, s, e) > 0.2 and length < 30:
            continue  # a piece of a title sequence, not a scene
        if i < last_text and runtime - e > POST_GAP:
            if MIN_SCENE <= length <= MAX_SCENE:
                strong = sum(isinstance(items[j], Group) and items[j].kind == "credits" for j in (i - 1, i + 1) if 0 <= j < len(items))
                conf = 0.55 + 0.2 * _black_near(items, i) + 0.1 * strong
                scenes.append(Scene("mid", s, e, round(min(conf, 0.95), 2)))
        elif runtime - e <= POST_GAP and MIN_SCENE / 2 <= length <= MAX_SCENE:
            conf = 0.6 + 0.2 * _black_near(items, i) + (0.1 if runtime - e <= 30 else 0)
            scenes.append(Scene("post", s, min(e, runtime), round(min(conf, 0.95), 2)))

    has_cards = any(isinstance(it, Group) and it.kind == "credits" and it.length >= 60 for it in items)
    return Result(credits_start, 0.85 if has_cards else 0.6, scenes, groups)


def _lettering(f: Features, start: float, end: float) -> float:
    """Share of frames in a stretch with lettering on them."""
    mask = (f.times >= start) & (f.times < end)
    return float((f.text[mask] > 0.004).mean()) if mask.any() else 0.0


def _black_near(items, i: int) -> bool:
    """Whether the picture stretch at i starts right after a fade to black."""
    prev = items[i - 1] if i > 0 else None
    return isinstance(prev, Group) and (prev.kind == "filler" or prev.end - prev.start < 4)


def _window_mean(x: np.ndarray, width: int) -> np.ndarray:
    if width <= 1 or len(x) == 0:
        return x
    return np.convolve(x, np.ones(width) / width, mode="same")


def _majority(labels: np.ndarray, width: int) -> np.ndarray:
    if len(labels) == 0:
        return labels
    half = width // 2
    padded = np.pad(labels, half, mode="edge")
    counts = np.stack([
        np.convolve((padded == k).astype(float), np.ones(width), mode="valid") for k in range(6)
    ])
    return counts.argmax(axis=0).astype(np.int8)
