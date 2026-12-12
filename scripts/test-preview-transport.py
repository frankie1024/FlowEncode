import hashlib
import mmap
from pathlib import Path
import sys
import tempfile
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "FlowEncode/Assets/VapourSynthEditor/python"))
from preview_host import PreviewSession

script = """
import vapoursynth as vs
for i, (w, h, fmt) in enumerate([(128, 64, vs.YUV420P8), (129, 67, vs.YUV444P10),
                                  (256, 128, vs.YUV420P10), (73, 51, vs.RGB24)]):
    clip = vs.core.std.BlankClip(width=w, height=h, format=fmt, length=3,
        color=([17, 90, 240] if i in (0, 3) else [700, 400, 80]))
    if i == 2:
        clip = clip.std.SetFrameProps(_Transfer=16, _Primaries=9, _Matrix=9)
    clip.set_output(i)
"""
with tempfile.TemporaryDirectory() as directory:
    session = PreviewSession({"content": script, "workingDirectory": directory})
    path = Path(directory) / "frame.raw"
    for capacity in (512000, 256000):
        name = "Local\\FlowEncode.Test." + uuid.uuid4().hex
        with mmap.mmap(-1, capacity, tagname=name) as buf:
            old = session.shared_buffer.mapping
            for i, options in [(0, {}), (1, {}), (2, {"tone_map_hdr": True}),
                               (0, {"separate_fields": True}), (1, {"legal_range_alert": True}),
                               (3, {}), (2, {}), (0, {})]:
                session.render_frame(i, 1, raw_path=str(path), **options)
                result = session.render_frame(i, 1, "sharedMemory", name, capacity, **options)
                expected = path.read_bytes()
                actual = buf[:result["pixelBytes"]]
                assert hashlib.sha256(actual).digest() == hashlib.sha256(expected).digest() and actual == expected
                assert old is None or old.closed
                assert result["pixelBytes"] == result["width"] * result["height"] * 4
    session.shared_buffer.close()
print("16 frame transfers byte-identical")
