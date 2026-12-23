"""Verify modern vsview named outputs, alpha rendering modes, and pixel alpha sampling."""

import json
import mmap
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid

import numpy as np

HELPER = Path(__file__).resolve().parents[1] / "FlowEncode" / "Assets" / "VapourSynthEditor" / "python"
sys.path.insert(0, str(HELPER))

from preview_host import PreviewSession


def run_tests():
    script = """
import vapoursynth as vs
from vsview import set_output
from vsview.api.info import is_preview

assert is_preview() is True

core = vs.core
src = core.std.BlankClip(width=64, height=64, format=vs.RGB24, length=5, color=[20, 40, 60])
mask = core.std.BlankClip(width=32, height=32, format=vs.GRAY8, length=2, color=[200])
named_prop = core.std.BlankClip(width=64, height=64, format=vs.YUV420P8, length=5, color=[128, 128, 128]).std.SetFrameProp("Name", data="PropNamed")

set_output(src, "SourceClip", alpha=mask)
named_prop.set_output(1)
set_output(src, "AutoIndexClip")
"""

    with tempfile.TemporaryDirectory() as directory:
        had_vsview = "vsview" in sys.modules
        session = PreviewSession({"content": script, "workingDirectory": directory})
        assert ("vsview" in sys.modules) == had_vsview, "vsview shim leaked into sys.modules"

        outputs = session.describe_outputs()
        assert len(outputs) == 3, f"Expected 3 outputs, got {len(outputs)}"

        assert outputs[0]["index"] == 0
        assert outputs[0]["name"] == "SourceClip"
        assert outputs[0]["hasAlpha"] is True
        assert outputs[0]["alphaFormatName"] == "Gray8"
        assert outputs[0]["alphaBitsPerSample"] == 8

        assert outputs[1]["index"] == 1
        assert outputs[1]["name"] == "PropNamed"
        assert outputs[1]["hasAlpha"] is False

        assert outputs[2]["index"] == 2
        assert outputs[2]["name"] == "AutoIndexClip"
        assert outputs[2]["hasAlpha"] is False

        # Test all 4 alpha modes including frame 4 (> mask length 2) and mismatched mask resolution (32x32 -> 64x64)
        raw_path = os.path.join(directory, "frame.raw")
        rendered = {}
        for mode in ("none", "mask_tint", "checkerboard", "alpha_plane"):
            resp = session.render_frame(0, 4, raw_path=raw_path, alpha_mode=mode)
            assert resp["width"] == 64 and resp["height"] == 64
            buf = np.frombuffer(Path(raw_path).read_bytes(), dtype=np.uint8).reshape(64, 64, 4)
            rendered[mode] = buf.copy()

        # none: pure RGB(20, 40, 60) -> BGRA(60, 40, 20, 255)
        assert tuple(rendered["none"][0, 0, :3]) == (60, 40, 20)
        # alpha_plane: GRAY8(200) -> BGRA(200, 200, 200)
        assert abs(int(rendered["alpha_plane"][0, 0, 2]) - 200) <= 2
        # mask_tint: blended toward magenta (255, 48, 196) so R increases dramatically
        assert int(rendered["mask_tint"][0, 0, 2]) > int(rendered["none"][0, 0, 2]) + 60
        # checkerboard: pixels at (0,0) vs (16,0) differ due to alternating checker tiles
        assert tuple(rendered["checkerboard"][0, 0, :3]) != tuple(rendered["checkerboard"][0, 16, :3])

        # Non-alpha output gracefully ignores alpha_mode
        resp_no_alpha = session.render_frame(1, 0, raw_path=raw_path, alpha_mode="mask_tint")
        assert resp_no_alpha["width"] == 64

        # Pixel sampling includes alphaRaw & alphaNormalized on output 0, None on output 1
        sample0 = session.sample_pixel(0, 4, 10, 10)
        assert sample0["alphaRaw"] == 200.0
        assert abs(sample0["alphaNormalized"] - (200.0 / 255.0)) < 0.001
        assert sample0["alphaBitsPerSample"] == 8

        sample1 = session.sample_pixel(1, 0, 10, 10)
        assert sample1["alphaRaw"] is None

        session.shared_buffer.close()

    # Subprocess JSON-RPC + SharedMemory end-to-end smoke test (matches C# VapourSynthPreviewService protocol)
    host_script = HELPER / "preview_host.py"
    rpc_script = """
import vapoursynth as vs
from vsview import set_output
from vsview.api.info import is_preview

core = vs.core
a = core.std.BlankClip(width=128, height=72, format=vs.YUV420P10, length=4, color=[320, 512, 512])
b = core.std.BlankClip(width=128, height=72, format=vs.YUV420P10, length=4, color=[700, 512, 512])
m10 = core.std.BlankClip(width=128, height=72, format=vs.GRAY10, length=4, color=[1023])
if is_preview():
    set_output(a, "Source (10-bit)", alpha=m10)
    set_output(b, "Filtered: Den/Deb")
else:
    b.set_output(0)
"""
    with tempfile.TemporaryDirectory() as directory:
        startup_path = Path(directory) / "startup.json"
        startup_path.write_text(
            json.dumps({
                "sourceFilePath": None,
                "displayName": "smoke.vpy",
                "content": rpc_script,
                "workingDirectory": directory,
            }),
            encoding="utf-8",
        )
        proc = subprocess.Popen(
            [sys.executable, str(host_script), str(startup_path)],
            stdin=subprocess.PIPE,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
            encoding="utf-8",
        )
        try:
            ready = json.loads(proc.stdout.readline())
            assert ready["type"] == "ready", ready
            assert len(ready["outputs"]) == 2
            assert ready["outputs"][0]["name"] == "Source (10-bit)"
            assert ready["outputs"][0]["hasAlpha"] is True
            assert ready["outputs"][0]["alphaBitsPerSample"] == 10
            assert ready["outputs"][1]["name"] == "Filtered: Den/Deb"
            assert ready["outputs"][1]["hasAlpha"] is False

            shm_name = "Local\\FlowEncode.Smoke." + uuid.uuid4().hex
            cap = 128 * 72 * 4
            with mmap.mmap(-1, cap, tagname=shm_name) as buf:
                for req_id, mode in enumerate(("none", "mask_tint", "checkerboard", "alpha_plane"), start=1):
                    proc.stdin.write(json.dumps({
                        "command": "renderFrame",
                        "requestId": req_id,
                        "outputIndex": 0,
                        "frameNumber": 2,
                        "transportKind": "sharedMemory",
                        "sharedMemoryName": shm_name,
                        "sharedMemoryCapacity": cap,
                        "alphaMode": mode,
                    }) + "\n")
                    proc.stdin.flush()
                    resp = json.loads(proc.stdout.readline())
                    assert resp["type"] == "frame" and resp["requestId"] == req_id and resp["pixelBytes"] == cap, resp

                # Also verify separateFields + alphaMode combined
                proc.stdin.write(json.dumps({
                    "command": "renderFrame",
                    "requestId": 9,
                    "outputIndex": 0,
                    "frameNumber": 2,
                    "transportKind": "sharedMemory",
                    "sharedMemoryName": shm_name,
                    "sharedMemoryCapacity": cap,
                    "separateFields": True,
                    "alphaMode": "mask_tint",
                }) + "\n")
                proc.stdin.flush()
                resp_sf = json.loads(proc.stdout.readline())
                assert resp_sf["type"] == "frame" and resp_sf["requestId"] == 9 and resp_sf["pixelBytes"] == cap, resp_sf

                proc.stdin.write(json.dumps({
                    "command": "samplePixel",
                    "requestId": 10,
                    "outputIndex": 0,
                    "frameNumber": 2,
                    "x": 10,
                    "y": 10,
                }) + "\n")
                proc.stdin.flush()
                sp = json.loads(proc.stdout.readline())
                assert sp["type"] == "pixelSample" and sp["alphaRaw"] == 1023.0 and sp["alphaNormalized"] == 1.0, sp
                assert sp["alphaBitsPerSample"] == 10

            proc.stdin.write(json.dumps({"command": "close"}) + "\n")
            proc.stdin.flush()
            rc = proc.wait(timeout=10)
            stderr_text = proc.stderr.read()
            assert rc == 0, f"preview_host exited with {rc}: {stderr_text}"
        finally:
            if proc.poll() is None:
                proc.kill()

    print("test-preview-vsview-alpha: ALL PASSED")


if __name__ == "__main__":
    run_tests()
