import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "FlowEncode" / "Assets" / "VapourSynthEditor" / "python"))

import comparison_sampling as cs


class FakeFrame:
    def __init__(self, props):
        self.props = props

    def __enter__(self):
        return self

    def __exit__(self, exc_type, exc, tb):
        return False


class FakeStd:
    def __init__(self, clip):
        self._clip = clip

    def PlaneStats(self):
        return self._clip


class FakeClip:
    def __init__(self, props_fn, num_frames=1000, fps_num=24000, fps_den=1001):
        self._props_fn = props_fn
        self.num_frames = num_frames
        self.fps_num = fps_num
        self.fps_den = fps_den
        self.std = FakeStd(self)

    def get_frame(self, n):
        return FakeFrame(self._props_fn(n))


class ComparisonSamplingTests(unittest.TestCase):
    def test_same_picture_type_and_offset(self):
        # Source pattern repeats I, P, B, B, B, P
        pattern_a = ["I", "P", "B", "B", "B", "P"]
        # Encode pattern shifted and mixes P/B differently
        pattern_b = ["I", "B", "P", "B", "P", "B"]

        clip_a = FakeClip(lambda n: {"_PictType": pattern_a[n % len(pattern_a)].encode("ascii")}, num_frames=600)
        clip_b = FakeClip(lambda n: {"_PictType": pattern_b[n % len(pattern_b)].encode("ascii")}, num_frames=600)

        res = cs.select_comparison_frames(
            {0: clip_a, 1: clip_b},
            primary_output_index=0,
            target_specs=[{"outputIndex": 0, "frameOffset": 0}, {"outputIndex": 1, "frameOffset": 2}],
            start_frame=20,
            end_frame=550,
            normal_count=12,
            picture_types=["P", "B"],
            require_same_picture_type=True,
            seed="12345",
        )

        self.assertEqual(res["selectedCount"], 12)
        self.assertFalse(res["noPictureTypeMetadata"])
        for entry in res["frames"]:
            pt_a = entry["outputPictureTypes"]["0"]
            pt_b = entry["outputPictureTypes"]["1"]
            self.assertIn(pt_a, ("P", "B"))
            self.assertEqual(pt_a, pt_b)

    def test_seed_is_deterministic_and_skips_combed(self):
        clip = FakeClip(
            lambda n: {
                "_PictType": b"B" if n % 3 != 0 else b"P",
                "_Combed": 1 if n % 2 == 0 else 0,
            },
            num_frames=500,
        )

        kwargs = dict(
            video_outputs={0: clip},
            primary_output_index=0,
            target_specs=[{"outputIndex": 0, "frameOffset": 0}],
            start_frame=10,
            end_frame=480,
            normal_count=8,
            picture_types=["B"],
            skip_combed=True,
            seed="fixed-seed",
        )
        r1 = cs.select_comparison_frames(**kwargs)
        r2 = cs.select_comparison_frames(**kwargs)

        frames1 = [f["frameNumber"] for f in r1["frames"]]
        frames2 = [f["frameNumber"] for f in r2["frames"]]
        self.assertEqual(frames1, frames2)
        self.assertEqual(len(frames1), 8)
        for fnum in frames1:
            self.assertEqual(fnum % 2, 1)  # Never combed

    def test_dark_and_light_weighted_sampling(self):
        # Half of frames dark (~0.07), half bright (~0.75), all B-frames
        clip = FakeClip(
            lambda n: {
                "_PictType": b"B",
                "PlaneStatsAverage": 0.07 if n < 500 else 0.75,
            },
            num_frames=1000,
        )

        res = cs.select_comparison_frames(
            {0: clip},
            primary_output_index=0,
            target_specs=[{"outputIndex": 0, "frameOffset": 0}],
            start_frame=0,
            end_frame=999,
            normal_count=0,
            dark_count=5,
            light_count=5,
            picture_types=["B"],
            seed="luma-seed",
        )

        dark_frames = [f for f in res["frames"] if f["category"] == "dark"]
        light_frames = [f for f in res["frames"] if f["category"] == "light"]
        self.assertEqual(len(dark_frames), 5)
        self.assertEqual(len(light_frames), 5)
        self.assertTrue(all(f["lumaAverage"] <= 0.1 for f in dark_frames))
        self.assertTrue(all(f["lumaAverage"] >= 0.7 for f in light_frames))

    def test_brightness_pass_reuses_primary_metadata(self):
        reads = []

        def metadata(n):
            reads.append(n)
            return {"_PictType": b"B", "_Combed": n % 2, "PlaneStatsAverage": 0.07 if n < 100 else 0.75}

        clip = FakeClip(metadata, num_frames=200)
        result = cs.select_comparison_frames(
            {0: clip}, primary_output_index=0, target_specs=[{"outputIndex": 0}],
            start_frame=0, end_frame=199, normal_count=0, dark_count=3, light_count=3,
            skip_combed=True, picture_types=["B"], seed="metadata")
        self.assertEqual(result["selectedCount"], 6)
        self.assertEqual(len(reads), len(set(reads)))
        for item in result["frames"]:
            self.assertEqual(item["frameNumber"] % 2, 0)
            self.assertEqual(item["outputPictureTypes"]["0"], "B")

    def test_missing_pict_type_short_circuits(self):
        clip = FakeClip(lambda n: {}, num_frames=1000)
        res = cs.select_comparison_frames(
            {0: clip},
            primary_output_index=0,
            target_specs=[{"outputIndex": 0, "frameOffset": 0}],
            start_frame=0,
            end_frame=999,
            normal_count=10,
            picture_types=["B"],
            seed="missing",
        )
        self.assertTrue(res["noPictureTypeMetadata"])
        self.assertEqual(res["selectedCount"], 0)
        self.assertLessEqual(res["probedCount"], 15)

    def test_no_filter_fast_path_skips_frame_decoding(self):
        def fail_decode(_n):
            raise AssertionError("Fast path without picture-type/combed filtering should not decode frames")

        clip_a = FakeClip(fail_decode, num_frames=1000)
        clip_b = FakeClip(fail_decode, num_frames=1000)
        res = cs.select_comparison_frames(
            {0: clip_a, 1: clip_b},
            primary_output_index=0,
            target_specs=[{"outputIndex": 0, "frameOffset": 0}, {"outputIndex": 1, "frameOffset": 0}],
            start_frame=100,
            end_frame=900,
            normal_count=8,
            dark_count=0,
            light_count=0,
            picture_types=["I", "P", "B"],
            require_same_picture_type=False,
            skip_combed=False,
            seed="fast-path",
        )
        self.assertEqual(res["selectedCount"], 8)
        self.assertEqual(res["probedCount"], 0)
        self.assertFalse(res["noPictureTypeMetadata"])
        self.assertEqual(len(res["outputsMissingPictureType"]), 0)
        for entry in res["frames"]:
            self.assertGreaterEqual(entry["frameNumber"], 100)
            self.assertLessEqual(entry["frameNumber"], 900)
            self.assertIsNone(entry["primaryPictureType"])


if __name__ == "__main__":
    unittest.main()
