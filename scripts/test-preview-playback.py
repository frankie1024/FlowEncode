from concurrent.futures import Future
import json
from pathlib import Path
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parents[1] / "FlowEncode/Assets/VapourSynthEditor/python"
sys.path.insert(0, str(root))
from preview_host import PlaybackPrefetch


class Frame:
    def __init__(self):
        self.closed = False

    def close(self):
        assert not self.closed
        self.closed = True


class Clip:
    num_frames = 500

    def __init__(self):
        self.frames = {}
        self.sync = []

    def get_frame(self, n):
        self.sync.append(n)
        return Frame()

    def get_frame_async(self, n):
        future = self.frames[n] = Future()
        if n != 4:
            future.set_result(Frame())
        return future


queue = PlaybackPrefetch()
clip = Clip()
for n in range(3):
    queue.get(clip, n).close()
assert clip.sync == [0, 1] and clip.frames[2].result().closed
assert list(queue.pending) == [3, 4]
queue.get(clip, 90).close()
assert not queue.pending and clip.frames[3].result().closed
clip.frames[4].set_result(Frame())
assert clip.frames[4].result().closed
queue.get(clip, 91).close()
queue.get(Clip(), 92).close()
assert not queue.pending and clip.frames[92].result().closed and clip.frames[93].result().closed
clip.get_frame_async = lambda _: 1 / 0
queue.get(clip, 1).close()
queue.get(clip, 2).close()
assert clip.sync[-1] == 2 and not queue.pending

# A failing prefetched future must raise without synchronously re-decoding the same frame.
class FailingClip(Clip):
    def get_frame_async(self, n):
        future = self.frames[n] = Future()
        if n == 2:
            future.set_exception(RuntimeError("decode boom"))
        else:
            future.set_result(Frame())
        return future

fclip = FailingClip()
fqueue = PlaybackPrefetch()
fqueue.get(fclip, 0).close()
fqueue.get(fclip, 1).close()
try:
    fqueue.get(fclip, 2)
    raise AssertionError("Expected decode boom")
except RuntimeError as exc:
    assert "decode boom" in str(exc)
assert fclip.sync == [0, 1] and not fqueue.pending

source = """
import vapoursynth as vs
c = vs.core
src = c.std.BlankClip(width=128, height=64, length=30, format=vs.RGB24)
def select(n):
    if n == 4:
        raise vs.Error("bad frame")
    return src
c.std.FrameEval(src, eval=select).set_output()
"""
with tempfile.TemporaryDirectory() as tmp:
    start = Path(tmp) / "start.json"
    start.write_text(json.dumps({"content": source, "workingDirectory": tmp}), encoding="utf-8")
    commands = [dict(command="renderFrame", outputIndex=0, frameNumber=n, requestId=n,
                     rawPath=str(Path(tmp) / "out.raw"), playback=True, includeProperties=False)
                for n in [0, 1, 2, 3, 4, 5, 6, 18]]
    commands.extend([dict(command="stopPlayback"), dict(command="close")])
    result = subprocess.run([sys.executable, "-u", root / "preview_host.py", start],
                            input="".join(json.dumps(x) + "\n" for x in commands),
                            capture_output=True, encoding="utf-8", check=True, timeout=30)
    replies = [json.loads(x) for x in result.stdout.splitlines()]
    assert replies[0]["type"] == "ready", result.stderr
    assert len(replies) == 9
    for cmd, reply in zip(commands, replies[1:]):
        assert reply["requestId"] == cmd["requestId"]
        assert reply["type"] == ("error" if cmd["requestId"] == 4 else "frame"), reply
print("Playback queue, seek, fallback and host decode recovery passed")
