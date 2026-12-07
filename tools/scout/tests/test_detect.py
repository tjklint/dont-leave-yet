"""Detector tests on made-up timelines, so they run without any video."""

import unittest

import numpy as np

from dly_scout.detect import detect
from dly_scout.frames import FPS, Features

# Typical feature values for each kind of frame, taken from real movies.
KINDS = {
    "picture": dict(dark=0.3, level=90, flat=0.25, text=0.0005, detail=0.03, change=15),
    "dark_scene": dict(dark=0.8, level=17, flat=0.45, text=0.0004, detail=0.012, change=8),
    "black": dict(dark=1.0, level=0, flat=1.0, text=0.0, detail=0.0, change=0),
    "card": dict(dark=0.85, level=0, flat=0.85, text=0.015, detail=0.1, change=20),
    "grey_card": dict(dark=0.94, level=0, flat=0.93, text=0.0015, detail=0.035, change=5),
    "titles": dict(dark=0.5, level=60, flat=0.3, text=0.008, detail=0.06, change=25),
}


# 5.1 loudness (center, front left/right) for each kind of sound.
SOUNDS = {"talk": (600, 100), "music": (500, 1200), "quiet": (10, 10)}


def timeline(start: float, *parts: tuple) -> Features:
    """parts: (kind, seconds) or (kind, seconds, sound) in order, starting at `start` seconds in.
    Without any sound given, the file has no 5.1 audio."""
    cols = {k: [] for k in ("times", "dark", "level", "flat", "text", "detail", "change", "center", "sides")}
    has_sound = any(len(p) == 3 for p in parts)
    t = start
    for part in parts:
        kind, seconds = part[0], part[1]
        center, sides = SOUNDS[part[2]] if len(part) == 3 else (np.nan, np.nan)
        for _ in range(int(seconds * FPS)):
            cols["times"].append(t)
            for k, v in KINDS[kind].items():
                cols[k].append(v)
            cols["center"].append(center if has_sound else np.nan)
            cols["sides"].append(sides if has_sound else np.nan)
            t += 1 / FPS
    return Features(**{k: np.array(v, dtype=float) for k, v in cols.items()})


def end_of(f: Features) -> float:
    return float(f.times[-1] + 1 / FPS)


class DetectTests(unittest.TestCase):
    def test_mid_credits_scene_between_credit_cards(self):
        # Masters of the Universe: cards, a short scene, more cards.
        f = timeline(7000, ("picture", 600), ("black", 3), ("card", 270), ("black", 2),
                     ("picture", 25), ("black", 2), ("card", 200))
        r = detect(f, end_of(f))

        self.assertAlmostEqual(r.credits_start, 7603, delta=3)
        self.assertEqual([s.type for s in r.scenes], ["mid"])
        self.assertAlmostEqual(r.scenes[0].start, 7875, delta=3)
        self.assertAlmostEqual(r.scenes[0].end, 7900, delta=3)

    def test_post_credits_scene_runs_to_the_end(self):
        f = timeline(400, ("picture", 100), ("card", 100), ("picture", 15))
        r = detect(f, end_of(f))

        self.assertEqual([s.type for s in r.scenes], ["post"])
        self.assertAlmostEqual(r.scenes[0].end, end_of(f), delta=1)

    def test_scene_after_title_sequence_and_before_the_crawl(self):
        # The Marvels: picture, graphic titles over a dark background, a scene, then the crawl.
        f = timeline(5000, ("picture", 300), ("black", 2), ("titles", 30), ("grey_card", 120),
                     ("black", 3), ("picture", 90), ("black", 3), ("card", 400))
        r = detect(f, end_of(f))

        self.assertEqual([s.type for s in r.scenes], ["mid"])
        self.assertAlmostEqual(r.scenes[0].start, 5455, delta=4)
        self.assertLess(r.credits_start, 5340)

    def test_movie_without_a_scene(self):
        f = timeline(6000, ("picture", 900), ("black", 2), ("grey_card", 400), ("black", 5))
        r = detect(f, end_of(f))

        self.assertAlmostEqual(r.credits_start, 6902, delta=3)
        self.assertEqual(r.scenes, [])
        self.assertEqual(r.verdict(), "none")

    def test_dark_scenes_are_not_credits(self):
        f = timeline(6000, ("picture", 300), ("dark_scene", 200), ("picture", 300), ("card", 300))
        r = detect(f, end_of(f))

        self.assertAlmostEqual(r.credits_start, 6800, delta=3)
        self.assertEqual(r.scenes, [])

    def test_lettering_in_the_movie_does_not_start_the_credits(self):
        # Margin Call: a long stretch with signs and screens, minutes before the real credits.
        f = timeline(5000, ("picture", 200), ("titles", 90), ("picture", 600), ("card", 400))
        r = detect(f, end_of(f))

        self.assertAlmostEqual(r.credits_start, 5890, delta=3)
        self.assertEqual(r.scenes, [])

    def test_no_credits_found(self):
        f = timeline(6000, ("picture", 900))
        r = detect(f, end_of(f))

        self.assertIsNone(r.credits_start)
        self.assertEqual(r.scenes, [])

    def test_photos_inside_the_credits_are_not_scenes(self):
        f = timeline(6000, ("picture", 300), ("card", 120), ("picture", 5), ("card", 120))
        r = detect(f, end_of(f))

        self.assertEqual(r.scenes, [])


    def test_dialogue_makes_a_dark_scene_a_scene(self):
        # Civil War: credits music, a scene with people talking, then the crawl.
        f = timeline(8000, ("picture", 300, "talk"), ("titles", 110, "music"), ("black", 2, "quiet"),
                     ("dark_scene", 65, "talk"), ("black", 3, "quiet"), ("card", 400, "music"))
        r = detect(f, end_of(f))

        self.assertEqual([s.type for s in r.scenes], ["mid"])
        self.assertAlmostEqual(r.scenes[0].start, 8412, delta=4)

    def test_a_song_over_the_crawl_is_not_a_scene(self):
        f = timeline(6000, ("picture", 300, "talk"), ("black", 2, "quiet"), ("card", 400, "talk"))
        r = detect(f, end_of(f))

        self.assertEqual(r.scenes, [])
        self.assertAlmostEqual(r.credits_start, 6302, delta=3)


if __name__ == "__main__":
    unittest.main()
