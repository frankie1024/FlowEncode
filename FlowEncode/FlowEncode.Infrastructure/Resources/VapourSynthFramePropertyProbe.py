import concurrent.futures
import contextlib
import json
import math
import os
import runpy
import sys

FRAME_PROPERTY_TIMEOUT_SECONDS = 10.0
RESULT_PREFIX = "__FLOWENCODE_VS_PROBE__:"
UNAVAILABLE_MARKER = "__FLOWENCODE_VS_UNAVAILABLE__"

try:
    import vapoursynth as vs
except Exception as exc:
    print(f"{UNAVAILABLE_MARKER}:{exc}", file=sys.stderr, flush=True)
    sys.exit(2)


def normalize(value):
    if isinstance(value, bytes):
        return value.decode("utf-8", "replace")
    if isinstance(value, bool):
        return int(value)
    if isinstance(value, int):
        return value
    if isinstance(value, float):
        return value if math.isfinite(value) else None
    if isinstance(value, (list, tuple)):
        return [normalize(item) for item in value]

    try:
        return int(value)
    except Exception:
        pass
    try:
        parsed = float(value)
        return parsed if math.isfinite(parsed) else None
    except Exception:
        return str(value)


def main():
    source_path = os.path.abspath(sys.argv[1])
    source_dir = os.path.dirname(source_path)
    if source_dir and os.path.isdir(source_dir) and source_dir not in sys.path:
        sys.path.insert(0, source_dir)

    vs.clear_outputs()
    with contextlib.redirect_stdout(sys.stderr):
        runpy.run_path(source_path, run_name="__vapoursynth__")

    try:
        output = vs.get_output(0)
    except KeyError:
        print(
            "Script evaluation failed: No output node set at index 0 (missing set_output()).",
            file=sys.stderr,
            flush=True,
        )
        sys.exit(1)

    clip = getattr(output, "clip", output)
    fmt = getattr(clip, "format", None)
    result = {
        "width": int(getattr(clip, "width", 0) or 0),
        "height": int(getattr(clip, "height", 0) or 0),
        "frames": int(getattr(clip, "num_frames", 0) or 0),
        "format_name": getattr(fmt, "name", None) if fmt is not None else None,
        "bits": int(getattr(fmt, "bits_per_sample", 0) or 0) if fmt is not None else 0,
        "fps_num": int(getattr(clip, "fps_num", 0) or 0),
        "fps_den": int(getattr(clip, "fps_den", 0) or 0),
    }

    timed_out = False
    if result["frames"] > 0:
        try:
            with contextlib.redirect_stdout(sys.stderr):
                if hasattr(clip, "get_frame_async"):
                    future = clip.get_frame_async(0)
                    frame = future.result(timeout=FRAME_PROPERTY_TIMEOUT_SECONDS)
                else:
                    frame = clip.get_frame(0)
            props = frame.props
            for key in (
                "_Matrix",
                "_Primaries",
                "_Transfer",
                "_Range",
                "_ColorRange",
                "_ChromaLocation",
                "MasteringDisplayPrimariesX",
                "MasteringDisplayPrimariesY",
                "MasteringDisplayWhitePointX",
                "MasteringDisplayWhitePointY",
                "MasteringDisplayMaxLuminance",
                "MasteringDisplayMinLuminance",
                "ContentLightLevelMax",
                "ContentLightLevelAverage",
            ):
                if key in props:
                    normalized = normalize(props[key])
                    if normalized is not None:
                        result[key] = normalized
        except (TimeoutError, concurrent.futures.TimeoutError):
            timed_out = True
            result["frame_props_timed_out"] = True
        except Exception:
            pass

    print("\n" + RESULT_PREFIX + json.dumps(result, ensure_ascii=False), flush=True)
    if timed_out:
        sys.stdout.flush()
        sys.stderr.flush()
        os._exit(0)


if __name__ == "__main__":
    main()
