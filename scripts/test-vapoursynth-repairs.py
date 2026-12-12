"""Run with the Python/VapourSynth runtime that FlowEncode uses for preview."""

import json
from pathlib import Path
import shutil
import struct
import subprocess
import sys
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import numpy as np
import vapoursynth as vs


HELPER = Path(__file__).resolve().parents[1] / "FlowEncode" / "Assets" / "VapourSynthEditor" / "python"
sys.path.insert(0, str(HELPER))

from repair_analysis import analyze_banding, analyze_repairs, apply_statements, crop_samples, make_luma_clip
from repair_scan import block_group_limit, measure_blocks, deep_scan, occurrence_scope, read_chapters, read_playlist_seams, sample_windows


def make_clip(format_id, paint, width=512, height=288, full=False, length=6):
    base = vs.core.std.BlankClip(format=format_id, width=width, height=height, length=length).std.SetFrameProps(_Range=int(full))

    def modify(n, f):
        output = f.copy()
        for plane in range(3 if base.format.color_family == vs.RGB else 1):
            paint(n, np.asarray(output[plane]))
        return output

    return base.std.ModifyFrame(clips=base, selector=modify)


def letterbox(edges, *, black=16, content=110, noise=None, dark_edge=None, one_unbarred=False):
    left, top, right, bottom = edges

    def paint(index, pixels):
        h, w = pixels.shape
        if one_unbarred and index == 3:
            pixels[:] = content
            return
        pixels[:] = black
        pixels[top:h-bottom, left:w-right] = content
        if noise is not None:
            pixels[top-2:top, left+8:left+14] = noise
        if dark_edge is not None:
            pixels[top:top+2, left:w-right] = dark_edge
            pixels[h-bottom-2:h-bottom, left:w-right] = dark_edge

    return paint


class RepairTests(unittest.TestCase):
    def test_crop_ignores_sparse_noise_and_keeps_dark_picture(self):
        edges = (4, 8, 6, 10)
        cases = [
            (vs.YUV420P8, letterbox(edges, dark_edge=22), False),
            (vs.YUV420P8, letterbox(edges, black=0, dark_edge=12), True),
            (vs.YUV420P10, letterbox(edges, black=64, content=440, noise=112), False),
        ]
        for format_id, paint, full in cases:
            with self.subTest(format_id=format_id, full=full):
                clip = make_clip(format_id, paint, width=80, height=64, full=full)
                aligned, exact, _ = crop_samples(clip, make_luma_clip(clip), range(6))
                self.assertEqual((aligned, exact), (edges, edges))

    def test_uses_the_chroma_grid_in_each_direction(self):
        edges = (3, 7, 5, 9)
        for format_id, expected in [(vs.YUV420P8, (2, 6, 4, 8)), (vs.YUV422P8, (2, 7, 4, 9)),
                                    (vs.YUV444P8, edges), (vs.RGB24, edges)]:
            with self.subTest(format_id=format_id):
                clip = make_clip(format_id, letterbox(edges))
                aligned, exact, _ = crop_samples(clip, make_luma_clip(clip), range(6))
                self.assertEqual((aligned, exact), (expected, edges))

    def test_crop_detects_elevated_wrong_range_and_noisy_black_bars(self):
        edges = (6, 18, 8, 20)
        # 1) Limited-range Y=16 bars mistakenly tagged as full range (_Range=1 -> 16/255 = 0.063 > 5/255).
        wrong_range = make_clip(vs.YUV420P8, letterbox(edges, black=16, content=120), width=160, height=120, full=True, length=10)
        aligned, exact, _ = crop_samples(wrong_range, make_luma_clip(wrong_range), range(10))
        self.assertEqual((aligned, exact), (edges, edges))

        # 2) Elevated gray-black bars (Y=26 limited -> ~0.046 > 5/255).
        elevated = make_clip(vs.YUV420P8, letterbox(edges, black=26, content=140), width=160, height=120, full=False, length=10)
        aligned, exact, _ = crop_samples(elevated, make_luma_clip(elevated), range(10))
        self.assertEqual((aligned, exact), (edges, edges))

        # 3) Grainy/noisy black bars where >15% of bar pixels exceed 5/255.
        rng = np.random.default_rng(42)
        noise_frames = [rng.normal(0.0, 2.8, size=(120, 160)) for _ in range(10)]

        def noisy_bar(index, pixels):
            bar = np.clip(np.rint(18 + noise_frames[index]), 12, 30).astype(np.uint8)
            pixels[:] = bar
            pixels[18:120 - 20, 6:160 - 8] = 135

        noisy = make_clip(vs.YUV420P8, noisy_bar, width=160, height=120, full=False, length=10)
        aligned, exact, _ = crop_samples(noisy, make_luma_clip(noisy), range(10))
        self.assertEqual((aligned, exact), (edges, edges))

    def test_auto_crop_trims_soft_gray_transition_borders_without_overcropping(self):
        from preview_host import PreviewSession

        # 20px pure black + 2px feathered gray-black transition (top/bottom) -> exact 22px clean crop.
        script = """import numpy as np
import vapoursynth as vs
base = vs.core.std.BlankClip(format=vs.YUV420P8, width=160, height=120, length=16).std.SetFrameProps(_Range=0)
def paint(n, f):
    out = f.copy()
    y = np.asarray(out[0])
    y[:] = 16
    x = np.arange(160, dtype=np.float32)
    scene = np.clip(90 + 35 * np.sin((x + n * 17) / 14.0) + (n % 4) * 18, 60, 215)
    y[22:-22, :] = scene[None, :].astype(np.uint8)
    # 2px attenuated gray-black soft borders on top & bottom (rows 20..21 and -22..-21)
    y[20, :] = np.rint(16 + (scene - 16) * 0.25).astype(np.uint8)
    y[21, :] = np.rint(16 + (scene - 16) * 0.65).astype(np.uint8)
    y[-21, :] = np.rint(16 + (scene - 16) * 0.25).astype(np.uint8)
    y[-22, :] = np.rint(16 + (scene - 16) * 0.65).astype(np.uint8)
    return out
base.std.ModifyFrame(clips=base, selector=paint).set_output(0)

# Clean full-frame clip with gentle lens vignette and no dark borders -> must remain (0, 0, 0, 0).
clean = vs.core.std.BlankClip(format=vs.YUV420P8, width=160, height=120, length=16).std.SetFrameProps(_Range=0)
def paint_clean(n, f):
    out = f.copy()
    y = np.asarray(out[0])
    yy, xx = np.indices((120, 160), dtype=np.float32)
    vignette = 1.0 - 0.15 * (((yy - 60) / 60.0) ** 2 + ((xx - 80) / 80.0) ** 2) * 0.5
    base_val = 95 + (n % 5) * 20
    y[:] = np.clip(np.rint(16 + (base_val - 16) * vignette), 16, 235).astype(np.uint8)
    return out
clean.std.ModifyFrame(clips=clean, selector=paint_clean).set_output(1)
"""
        with TemporaryDirectory() as directory:
            session = PreviewSession({"content": script, "workingDirectory": directory})
            res_soft = session.auto_detect_crop(0, sample_count=16)
            self.assertEqual((res_soft["cropLeft"], res_soft["cropTop"], res_soft["cropRight"], res_soft["cropBottom"]),
                             (0, 22, 0, 22))
            self.assertIsNone(res_soft["cropRepair"])

            res_clean = session.auto_detect_crop(1, sample_count=16)
            self.assertEqual((res_clean["cropLeft"], res_clean["cropTop"], res_clean["cropRight"], res_clean["cropBottom"]),
                             (0, 0, 0, 0))

    def test_auto_crop_ignores_isolated_outlier_but_preserves_imax(self):
        # 1) 16 frames with (0, 20, 0, 20), 1 frame has a wide bright subtitle/flash inside bottom bar.
        def with_outlier(index, pixels):
            pixels[:] = 16
            pixels[20:-20, :] = 130
            if index == 7:
                pixels[-12:-6, 20:140] = 220

        clip_outlier = make_clip(vs.YUV420P8, with_outlier, width=160, height=120, length=16)
        aligned, exact, _ = crop_samples(clip_outlier, make_luma_clip(clip_outlier), range(16), robust_outliers=True)
        self.assertEqual((aligned, exact), ((0, 20, 0, 20), (0, 20, 0, 20)))

        # 2) Genuine IMAX: 4 out of 16 frames (25%) are full-screen -> must NOT crop them away.
        def imax(index, pixels):
            if index % 4 == 0:
                pixels[:] = 130
                return
            pixels[:] = 16
            pixels[20:-20, :] = 130

        clip_imax = make_clip(vs.YUV420P8, imax, width=160, height=120, length=16)
        aligned, exact, _ = crop_samples(clip_imax, make_luma_clip(clip_imax), range(16), robust_outliers=True)
        self.assertEqual((aligned, exact), ((0, 0, 0, 0), (0, 0, 0, 0)))

    def test_odd_border_recipe_removes_black_and_keeps_420(self):
        if not hasattr(getattr(vs.core, "fb", None), "FillBorders"):
            self.skipTest("FillBorders is unavailable.")
        for edges, expected_dims, expected_remainder in [
            ((0, 21, 0, 21), (512, 246), (0, 1, 0, 1)),
            ((0, 21, 0, 20), (512, 248), (0, 1, 0, 0)),
            ((1, 0, 0, 0), (512, 288), (1, 0, 0, 0)),
            ((3, 0, 5, 0), (504, 288), (1, 0, 1, 0)),
        ]:
            with self.subTest(edges=edges):
                clip = make_clip(vs.YUV420P8, letterbox(edges))
                result, _ = analyze_repairs(clip, range(6))
                crop = next(fix for fix in result["suggestions"] if fix["kind"] == "crop")
                self.assertNotIn("failure", crop)
                self.assertEqual(crop["edges"], edges)
                self.assertEqual(crop["remainder"], expected_remainder)
                self.assertIn("FillBorders", "\n".join(crop["statements"]))
                self.assertIn("src_width=", "\n".join(crop["statements"]))
                with apply_statements(clip, crop["statements"]).get_frame(0) as frame:
                    self.assertEqual((frame.width, frame.height), expected_dims)
                    self.assertEqual(frame.format.id, vs.YUV420P8)
                    self.assertTrue((np.asarray(frame[0]) == 110).all())

    def test_changing_aspect_keeps_the_widest_sample(self):
        clip = make_clip(vs.YUV420P8, letterbox((0, 20, 0, 22), one_unbarred=True))
        result, _ = analyze_repairs(clip, range(6))
        self.assertTrue(result["variableCrop"])
        self.assertTrue(any(fix["kind"] == "variable-crop" for fix in result["suggestions"]))
        self.assertFalse(any(fix["kind"] == "crop" for fix in result["suggestions"]))

    def test_scope_uses_distribution_and_sample_coverage(self):
        samples = [5, 15, 28, 39, 54, 68, 80, 90]
        self.assertEqual(occurrence_scope(samples, samples, 100)["scope"], "widespread")
        self.assertEqual(occurrence_scope(samples, samples[:4], 100)["scope"], "local")
        self.assertEqual(occurrence_scope(samples, samples[::2], 100)["scope"], "uncertain")
        self.assertEqual(occurrence_scope(samples[:2], samples[:2], 100)["scope"], "uncertain")

    def test_sample_windows_include_both_sides_of_a_chapter(self):
        clip = make_clip(vs.GRAY8, lambda n, pixels: pixels.fill(100 if n < 42 else 200), length=100)
        frames, windows = sample_windows(make_luma_clip(clip), [42])
        self.assertTrue({41, 42}.issubset(frames))
        self.assertFalse(any(first < 42 <= last for first, last, _ in windows))

    def test_subtitles_in_the_margin_block_global_crop(self):
        base = letterbox((0, 0, 0, 24))

        def paint(index, pixels):
            base(index, pixels)
            if 30 <= index <= 55:
                pixels[-14:-8, 180:206] = 190

        clip = make_clip(vs.GRAY8, paint, length=96)
        result, _ = analyze_repairs(clip, chapters=[48])
        findings = {suggestion["kind"]: suggestion for suggestion in result["suggestions"]}
        self.assertEqual(findings["crop"]["statements"], [])
        self.assertEqual(findings["subtitle"]["region"], [180, 274, 206, 280])

    def test_deep_scan_locates_freeze_and_isolated_black_frame(self):
        x = np.arange(512)

        def paint(index, pixels):
            if index == 30:
                pixels.fill(16)
                return
            position = 10 if 10 <= index <= 17 else index if index != 31 else 29
            pixels[:] = np.where((x + position * 12) % 200 < 80, 190, 60)

        clip = make_clip(vs.GRAY8, paint, length=48)
        findings = deep_scan(clip, make_luma_clip(clip), [], 0, 47)
        self.assertIn(("freeze", 10, 17), [finding[:3] for finding in findings])
        self.assertIn(("black-run", 30, 30), [finding[:3] for finding in findings])

    def test_deep_scan_recovers_after_decode_errors_and_corrupt_props(self):
        source = vs.core.std.BlankClip(format=vs.GRAY8, length=32, width=512, height=288, color=[96])

        def damage(n, f):
            if n == 7:
                raise vs.Error("Failed to decode")
            output = f.copy()
            if n == 8:
                output.props._Corrupt = 1
            if n == 9:
                output.props._DecodeError = 1
            return output

        clip = source.std.ModifyFrame(clips=source, selector=damage)
        beats = []
        events = deep_scan(clip, make_luma_clip(clip), [], 3, 24, lambda: beats.append(1))
        self.assertEqual(len(beats), 22)
        self.assertIn(("decode", 7, 9, 7, 0.0), events)
        self.assertIn(("freeze", 10, 24), [event[:3] for event in events])

    @unittest.skipUnless(shutil.which("ffmpeg"), "FFmpeg is unavailable.")
    def test_block_pass_writes_padded_frames_once_and_reports_each_frame(self):
        def paint(n, pixels):
            pixels[:] = np.random.default_rng(n).integers(0, 256, pixels.shape, np.uint8)

        gray = make_clip(vs.GRAY8, paint, width=514, length=19)
        beats = []
        with patch("repair_scan.subprocess.Popen", wraps=subprocess.Popen) as started:
            scores = measure_blocks("ffmpeg", gray, list(range(19)), lambda: beats.append(1))
        self.assertEqual(len(scores), 19)
        self.assertEqual(len(beats), 19)
        self.assertEqual(started.call_count, 1)
        reference = []
        for start in range(0, 19, 6):
            reference.extend(measure_blocks("ffmpeg", gray, list(range(start, min(19, start + 6))), lambda: None))
        self.assertEqual(scores, reference)

    @unittest.skipUnless(shutil.which("ffmpeg"), "FFmpeg is unavailable.")
    def test_large_block_graph_keeps_short_window_scores_separate(self):
        def paint(n, pixels):
            pixels[:] = np.random.default_rng(n).integers(0, 256, pixels.shape, np.uint8)

        gray = make_clip(vs.GRAY8, paint, width=100, height=90, length=320)
        indices = list(range(320))
        beats = []
        scores = measure_blocks("ffmpeg", gray, indices, lambda: beats.append(1), group_starts=indices)
        self.assertEqual(len(beats), len(indices))
        for index in (0, 6, 199, 319):
            reference = measure_blocks("ffmpeg", gray, [index], lambda: None)
            self.assertEqual(scores[index], reference[0])

    @unittest.skipUnless(shutil.which("ffmpeg"), "FFmpeg is unavailable.")
    def test_flat_frame_does_not_discard_block_scores_for_the_rest_of_the_scan(self):
        def paint(n, pixels):
            if n == 0:
                pixels.fill(16)
            else:
                pixels[:] = np.random.default_rng(n).integers(0, 256, pixels.shape, np.uint8)

        gray = make_clip(vs.GRAY8, paint, length=12)
        scores = measure_blocks("ffmpeg", gray, list(range(12)), lambda: None)
        self.assertEqual(len(scores), 12)
        self.assertTrue(all(np.isfinite(score) for score, _ in scores[1:]))

    def test_block_graph_budget_scales_with_resolution(self):
        self.assertEqual(block_group_limit(3840, 2160), 4)
        self.assertEqual(block_group_limit(7680, 4320), 1)
        self.assertEqual(block_group_limit(15360, 8640), 1)
        self.assertEqual(block_group_limit(1920, 1080), 16)

    @unittest.skipUnless(shutil.which("ffmpeg"), "FFmpeg is unavailable.")
    def test_block_batches_preserve_irregular_window_boundaries(self):
        def paint(n, pixels):
            pixels[:] = np.random.default_rng(n).integers(0, 256, pixels.shape, np.uint8)

        gray = make_clip(vs.GRAY8, paint, width=514, length=23)
        indices = list(range(22, -1, -1))
        starts = [0, 6, 8, 9, 15, 18, 22]
        beats = []
        with patch("repair_scan.block_group_limit", return_value=3), \
                patch("repair_scan.subprocess.Popen", wraps=subprocess.Popen) as started:
            actual = measure_blocks("ffmpeg", gray, indices, lambda: beats.append(1), starts)
        self.assertEqual(started.call_count, 3)
        self.assertEqual(len(beats), len(indices))
        expected = []
        for first, last in zip(starts, starts[1:] + [len(indices)]):
            expected.extend(measure_blocks("ffmpeg", gray, indices[first:last], lambda: None))
        self.assertEqual(actual, expected)

    def test_play_item_timing_is_checked_against_video_length(self):
        clip = make_clip(vs.GRAY8, lambda n, pixels: pixels.fill(99), length=48)
        play_item = b"00001M2TS" + b"\x00" * 3 + struct.pack(">II", 90000, 135000)
        table = struct.pack(">HHH", 0, 2, 0) + (struct.pack(">H", len(play_item)) + play_item) * 2
        file_data = b"MPLS0200" + struct.pack(">I", 32) + b"\x00" * 20 + struct.pack(">I", len(table)) + table
        with TemporaryDirectory() as directory:
            playlist = Path(directory) / "00001.mpls"
            playlist.write_bytes(file_data)
            self.assertEqual(read_playlist_seams(playlist, clip), [24])
            self.assertEqual(read_playlist_seams(playlist, clip[:20]), [])

    def test_dirty_edge_after_cropping(self):
        if not (hasattr(vs.core, "edgefixer") or hasattr(vs.core, "fb")):
            self.skipTest("EdgeFixer and FillBorders are unavailable.")
        paint_borders = letterbox((4, 8, 6, 10))

        def paint(index, pixels):
            paint_borders(index, pixels)
            pixels[8, 4:-6] = 160

        clip = make_clip(vs.YUV420P8, paint)
        result, _ = analyze_repairs(clip, range(6))
        suggested = [fix for fix in result["suggestions"] if fix.get("method") != "manual"]
        self.assertEqual([fix["kind"] for fix in suggested], ["crop", "edge"])
        crop, edge = suggested
        self.assertNotIn("failure", edge)
        self.assertEqual(tuple(edge["edges"]), (0, 1, 0, 0))
        fixed = apply_statements(clip, crop["statements"] + edge["statements"])
        with fixed.get_frame(0) as frame:
            luma = np.asarray(frame[0])
            self.assertLess(abs(float(luma[0, 100]) - float(luma[1, 100])), 10)

    def test_diagonal_staircases_yield_review_frames(self):
        y, x = np.indices((288, 512))

        def paint(index, pixels):
            pixels[:] = np.where((x - y // 2) % 100 < 45, 192, 80)

        clip = make_clip(vs.YUV420P8, paint)
        result, _ = analyze_repairs(clip, range(6))
        aa = next(fix for fix in result["suggestions"] if fix["kind"] == "aa")
        self.assertEqual(len(aa["frames"]), 3)
        if hasattr(vs.core, "znedi3"):
            self.assertNotIn("failure", aa)

    def test_cambi_sample_yields_deband_suggestion(self):
        if not hasattr(getattr(vs.core, "akarin", None), "Cambi"):
            self.skipTest("CAMBI is unavailable.")

        def paint(index, pixels):
            pixels[:] = 128 + 2 * (np.arange(pixels.shape[1]) // 8)

        clip = make_clip(vs.GRAY10, paint, width=1280, height=720)
        result = analyze_banding(clip, clip, [0, 1, 2])
        self.assertEqual([fix["kind"] for fix in result["suggestions"]], ["deband"])
        if hasattr(vs.core, "vszip"):
            self.assertNotIn("failure", result["suggestions"][0])

    def test_ffmpeg_pq_cambi_reports_region_and_local_range(self):
        ffmpeg = shutil.which("ffmpeg")
        if not ffmpeg:
            self.skipTest("FFmpeg is unavailable.")

        def paint(index, pixels):
            pixels[:] = 128 + 2 * (np.arange(pixels.shape[1]) // 8) if 3 <= index <= 8 else 200

        clip = make_clip(vs.GRAY10, paint, width=640, height=360, length=16).std.SetFrameProps(_Transfer=16)
        beats = []
        with patch("repair_scan.subprocess.Popen", wraps=subprocess.Popen) as started:
            result = analyze_banding(clip, clip, [5], ffmpeg, [(0, 10, 5)], progress=lambda: beats.append(1))
        self.assertEqual(started.call_count, 3)
        self.assertGreaterEqual(len(beats), 12)
        self.assertFalse(result.get("bandingScanFailure"), result)
        finding = result["suggestions"][0]
        self.assertEqual(finding["evidence"], "cambi-pq")
        self.assertEqual(finding["ranges"], [{"start": 3, "end": 8}])
        self.assertEqual(len(finding["region"]), 4)

    def test_preview_host_reports_exact_and_aligned_odd_crop(self):
        if not hasattr(getattr(vs.core, "fb", None), "FillBorders"):
            self.skipTest("FillBorders is unavailable.")
        script = """import numpy as np
import vapoursynth as vs
base = vs.core.std.BlankClip(format=vs.YUV420P8, width=80, height=102, length=3).std.SetFrameProps(_Range=0)
def paint(n, f):
    output = f.copy()
    pixels = np.asarray(output[0])
    pixels[:] = 16
    pixels[21:-21] = 110
    return output
base.std.ModifyFrame(clips=base, selector=paint).set_output(0)
"""
        with TemporaryDirectory() as path:
            startup = Path(path) / "startup.json"
            startup.write_text(json.dumps({"content": script}), encoding="utf-8")
            result = subprocess.run([sys.executable, HELPER / "preview_host.py", startup],
                                    input='{"command":"autoDetectCrop","outputIndex":0,"requestId":1}\n{"command":"close"}\n',
                                    text=True, capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        ready, crop = map(json.loads, result.stdout.splitlines())
        self.assertEqual(ready["type"], "ready")
        self.assertEqual(crop["type"], "autoCrop", result.stderr)
        self.assertEqual((crop["cropTop"], crop["cropBottom"]), (20, 20))
        self.assertEqual(crop["cropRepair"]["edges"], [0, 21, 0, 21])
        self.assertNotIn("failure", crop["cropRepair"])

    def test_diagnose_script_ignores_repair_block_output_and_alpha_odd_crop(self):
        script = """import vapoursynth as vs
core = vs.core
src = core.std.BlankClip(format=vs.YUV420P8, width=80, height=102, length=3)
src.set_output(0)

# FlowEncode picture repairs
import vapoursynth as _fe_repair_vs
_fe_repair_output = _fe_repair_vs.get_output(0)
def _fe_apply_picture_repairs(_fe_repair_clip):
    return _fe_repair_clip
_fe_repaired = _fe_apply_picture_repairs(_fe_repair_output.clip)
_fe_repair_alpha = _fe_repair_output.alpha
if _fe_repair_alpha is not None:
    _fe_repair_alpha = _fe_repair_alpha.std.Crop(top=21, bottom=21)
_fe_repaired.set_output(0, alpha=_fe_repair_alpha, alt_output=_fe_repair_output.alt_output)
"""
        result = subprocess.run([sys.executable, HELPER / "diagnose_script.py"],
                                input=json.dumps({"filePath": "<test.vpy>", "content": script}),
                                text=True, capture_output=True, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        payload = json.loads(result.stdout)
        codes = [item["code"] for item in payload["diagnostics"]]
        self.assertNotIn("vapoursynth-duplicate-output-index", codes)
        self.assertNotIn("vapoursynth-odd-crop", codes)

    def test_hdr_tonemap_handles_unspecified_matrix_and_primaries(self):
        from preview_host import PreviewSession

        script = """import vapoursynth as vs
clip = vs.core.std.BlankClip(format=vs.YUV420P10, width=64, height=64, length=2)
clip = clip.std.SetFrameProps(_Matrix=2, _Transfer=16, _Primaries=2, _Range=0)
clip.set_output(0)
"""
        with TemporaryDirectory() as directory:
            session = PreviewSession({"content": script, "workingDirectory": directory})
            render_clip = session._prepare_render_clip(0, tone_map_hdr=True, tone_map_target_nits=203.0)
            with render_clip.get_frame(0) as frame:
                self.assertEqual(frame.format.id, vs.RGB24)

    def test_smart_sampling_handles_short_and_long_clips(self):
        try:
            import awsmfunc as awf
        except ImportError:
            self.skipTest("awsmfunc is unavailable.")

        for length in (50, 240, 20000):
            with self.subTest(length=length):
                src = vs.core.std.BlankClip(format=vs.YUV420P8, width=64, height=64, length=length)
                sample = src
                _sample_offset = min(5000, max(0, (src.num_frames - 100) // 3))
                if src.num_frames > _sample_offset * 2 + 100:
                    sample = awf.SelectRangeEvery(src, every=3000, length=100, offset=[_sample_offset, _sample_offset])
                self.assertGreater(sample.num_frames, 0)
                with sample.get_frame(0):
                    pass

    def test_preview_legal_range_alert_uses_native_yuv_codes(self):
        from preview_host import PreviewSession

        script = """import vapoursynth as vs
import numpy as np
base = vs.core.std.BlankClip(format=vs.YUV420P10, width=64, height=16, length=1)
def paint(n, f):
    out = f.copy()
    y = np.asarray(out[0])
    y[:, :20] = 64     # legal 10-bit black (16 << 2)
    y[:, 20:40] = 940  # legal 10-bit white (235 << 2)
    y[:, 40:52] = 40   # below legal black -> cyan
    y[:, 52:] = 980    # above legal white -> red
    return out
base.std.ModifyFrame(clips=base, selector=paint).set_output(0)
"""
        with TemporaryDirectory() as directory:
            session = PreviewSession({"content": script, "workingDirectory": directory})
            raw_path = Path(directory) / "frame.bgra"
            session.render_frame(0, 0, raw_path=str(raw_path), legal_range_alert=True)
            bgra = np.fromfile(raw_path, dtype=np.uint8).reshape(16, 64, 4)
            # Legal black & white must remain neutral gray (R == G == B) with zero false alerts.
            self.assertEqual(int(bgra[4, 10, 0]), int(bgra[4, 10, 2]))
            self.assertEqual(int(bgra[4, 30, 0]), int(bgra[4, 30, 2]))
            # Underflow -> cyan (B=255, G=184, R=0), overflow -> red (B=41, G=41, R=255).
            self.assertEqual(tuple(int(v) for v in bgra[4, 45, :3]), (255, 184, 0))
            self.assertEqual(tuple(int(v) for v in bgra[4, 58, :3]), (41, 41, 255))

    def test_preview_separate_fields_and_float_chroma_plane(self):
        from preview_host import PreviewSession

        script = """import vapoursynth as vs
import numpy as np
# Progressive clip without _FieldBased: alternating top/bottom lines.
base = vs.core.std.BlankClip(format=vs.YUV420P8, width=32, height=16, length=1)
def paint_lines(n, f):
    out = f.copy()
    y = np.asarray(out[0])
    y[0::2, :] = 40
    y[1::2, :] = 200
    return out
base.std.ModifyFrame(clips=base, selector=paint_lines).set_output(0)

# 32-bit float YUV with negative chroma U = -0.25 (should map around 64, not crush to 0).
flt = vs.core.std.BlankClip(format=vs.YUV444PS, width=16, height=16, length=1, color=[0.5, -0.25, 0.25])
flt.set_output(1)
"""
        with TemporaryDirectory() as directory:
            session = PreviewSession({"content": script, "workingDirectory": directory})
            fields_path = Path(directory) / "fields.bgra"
            session.render_frame(0, 0, raw_path=str(fields_path), separate_fields=True)
            fields_bgra = np.fromfile(fields_path, dtype=np.uint8).reshape(16, 32, 4)
            # Top half should be much darker than bottom half (fields actually separated!).
            self.assertLess(int(fields_bgra[2, 10, 0]), 80)
            self.assertGreater(int(fields_bgra[13, 10, 0]), 180)

            u_path = Path(directory) / "u.bgra"
            session.render_frame(1, 0, raw_path=str(u_path), plane_mode="u")
            u_bgra = np.fromfile(u_path, dtype=np.uint8).reshape(16, 16, 4)
            self.assertGreater(int(u_bgra[4, 4, 0]), 50)
            self.assertLess(int(u_bgra[4, 4, 0]), 80)

    def test_preview_sample_pixel_and_spatial_align_fixes(self):
        from preview_host import PreviewSession

        script = """import vapoursynth as vs
import numpy as np
# Clip A: 128x64 with alternating field rows and bright bar at x=40..56
base = vs.core.std.BlankClip(format=vs.YUV420P8, width=128, height=64, length=4)
def paint_a(n, f):
    out = f.copy()
    y = np.asarray(out[0])
    y[0::2, :] = 40
    y[1::2, :] = 200
    y[:, 40:56] = 220
    return out
a = base.std.ModifyFrame(clips=base, selector=paint_a)
# Clip B: half-resolution (64x32) version of Clip A (mismatched resolution spatial align)
b = a.resize.Spline36(width=64, height=32)
a.set_output(0)
b.set_output(1)
"""
        with TemporaryDirectory() as directory:
            session = PreviewSession({"content": script, "workingDirectory": directory})
            outputs = session.describe_outputs()
            self.assertEqual((outputs[0]["subsamplingW"], outputs[0]["subsamplingH"]), (1, 1))

            # SeparateFields sample_pixel: top half (y=2) should read ~40, bottom half (y=40) should read ~200.
            s_top = session.sample_pixel(0, 0, 10, 2, separate_fields=True)
            s_bot = session.sample_pixel(0, 0, 10, 40, separate_fields=True)
            self.assertEqual(int(round(s_top["plane0Raw"])), 40)
            self.assertEqual(int(round(s_bot["plane0Raw"])), 200)

            # Spatial alignment across mismatched resolutions (128x64 vs 64x32) should report ~0 shift.
            aligned = session.auto_align_spatial(0, 1, 0, 0)
            self.assertLess(abs(aligned["offsetX"]), 0.5)
            self.assertLess(abs(aligned["offsetY"]), 0.5)

            # Subprocess ready payload must omit removed hasNativeRes.
            startup = Path(directory) / "startup.json"
            startup.write_text(json.dumps({"content": script}), encoding="utf-8")
            proc = subprocess.run(
                [sys.executable, HELPER / "preview_host.py", startup],
                input='{"command":"close"}\n',
                text=True, capture_output=True, timeout=30,
            )
            self.assertEqual(proc.returncode, 0, proc.stderr)
            ready = json.loads(proc.stdout.splitlines()[0])
            self.assertNotIn("hasNativeRes", ready)


if __name__ == "__main__":
    unittest.main()
