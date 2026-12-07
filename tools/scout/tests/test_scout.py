import json
import tempfile
import unittest
from pathlib import Path

from dly_scout.jellyfin import to_movie
from dly_scout.review import Store
from dly_scout.scout import parse_time, submission

SCOUT = {
    "scoutVersion": 1, "status": "pending", "file": "/movies/The Marvels.mkv", "tmdbId": 609681,
    "title": "The Marvels ", "year": 2023, "flags": {"mid": True, "post": True}, "runtimeSec": 6284.278,
    "creditsStartSec": 5540.0, "creditsConfidence": 0.85,
    "scenes": [{"type": "mid", "startSec": 5753.0, "endSec": 5836.0, "confidence": 0.75}], "groups": [],
}


class SubmissionTests(unittest.TestCase):
    def test_matches_the_plugin_share_format(self):
        sub = submission(SCOUT, 5593.04, [{"type": "mid", "startSec": 5755, "endSec": 5848.26}])

        self.assertEqual(sub, {
            "schema": 1, "tmdbId": 609681, "title": "The Marvels", "runtimeSec": 6284.3,
            "creditsStartSec": 5593.0, "scenes": [{"type": "mid", "startSec": 5755.0, "endSec": 5848.3}],
        })

    def test_no_scene_and_unknown_credits(self):
        sub = submission(SCOUT, None, [])

        self.assertNotIn("creditsStartSec", sub)
        self.assertEqual(sub["scenes"], [])

    def test_scenes_are_sorted_and_clamped_to_the_runtime(self):
        sub = submission(SCOUT, None, [
            {"type": "post", "startSec": 6270, "endSec": 6300},
            {"type": "mid", "startSec": 5755, "endSec": 5848},
        ])

        self.assertEqual([s["type"] for s in sub["scenes"]], ["mid", "post"])
        self.assertEqual(sub["scenes"][1]["endSec"], 6284.3)


class TimeTests(unittest.TestCase):
    def test_parses_clock_times(self):
        self.assertEqual(parse_time("1:52:30"), 6750)
        self.assertEqual(parse_time("52:30.5"), 3150.5)
        self.assertEqual(parse_time("90"), 90)

    def test_rejects_junk(self):
        with self.assertRaises(ValueError):
            parse_time("1h52")


class JellyfinTests(unittest.TestCase):
    def test_reads_flags_and_maps_paths(self):
        movie = to_movie({
            "Name": "Iron Man", "ProductionYear": 2008, "Path": "/media/movies/Iron Man.mkv",
            "ProviderIds": {"Tmdb": "1726"}, "Tags": ["aftercreditsstinger", "superhero"],
        }, [("/media", "/mnt/storage/media")])

        self.assertEqual(movie.file, "/mnt/storage/media/movies/Iron Man.mkv")
        self.assertEqual(movie.tmdb_id, 1726)
        self.assertEqual(movie.flags, {"mid": False, "post": True})

    def test_skips_movies_without_a_tmdb_id(self):
        self.assertIsNone(to_movie({"Name": "Home video", "Path": "/x.mkv", "ProviderIds": {}}, []))


class StoreTests(unittest.TestCase):
    def test_save_writes_a_submission_and_marks_it_reviewed(self):
        with tempfile.TemporaryDirectory() as d:
            out = Path(d)
            (out / "609681.scout.json").write_text(json.dumps(SCOUT))
            store = Store(out)

            store.save("609681", 5593, [{"type": "mid", "startSec": 5755, "endSec": 5848}])

            sub = json.loads((out / "609681.submission.json").read_text())
            self.assertEqual(sub["scenes"][0]["startSec"], 5755.0)
            self.assertEqual(store.scouts()[0]["status"], "saved")

            store.skip("609681")
            self.assertFalse((out / "609681.submission.json").exists())
            self.assertEqual(store.scouts()[0]["status"], "skipped")

    def test_ids_must_be_numbers(self):
        with tempfile.TemporaryDirectory() as d:
            with self.assertRaises(KeyError):
                Store(Path(d)).get("../../etc/passwd")


if __name__ == "__main__":
    unittest.main()
