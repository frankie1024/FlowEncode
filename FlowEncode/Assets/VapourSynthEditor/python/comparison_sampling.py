from __future__ import annotations

import itertools
import math
import random
import time
from bisect import bisect_left

DARK_CURVE_PARAMS = (0.065, 0.015, 0.15)
LIGHT_CURVE_PARAMS = (0.75, 0.18, 0.35)
VALID_PICTURE_TYPES = ("I", "P", "B")


def normalize_picture_type(raw_value):
    if raw_value is None:
        return None
    if isinstance(raw_value, bytes):
        text = raw_value.decode("utf-8", errors="replace")
    else:
        text = str(raw_value)
    cleaned = text.strip().upper()
    if not cleaned:
        return None
    if cleaned[0] in VALID_PICTURE_TYPES:
        return cleaned[0]
    return cleaned


def asymmetric_gaussian(x, mu, sigma_left, sigma_right):
    sigma = sigma_left if x < mu else sigma_right
    if sigma <= 0.0:
        return 1.0 if x == mu else 0.0
    return math.exp(-((x - mu) ** 2) / (2.0 * (sigma ** 2)))


def build_cdf(weights):
    if not weights:
        return [], 0.0
    cdf = list(itertools.accumulate(max(0.0, float(w)) for w in weights))
    total_weight = cdf[-1] if cdf else 0.0
    if total_weight <= 1e-9:
        cdf = list(itertools.accumulate(1.0 for _ in weights))
        total_weight = float(len(weights))
    return cdf, total_weight


def resolve_clip_fps(clip):
    fps_num = int(getattr(clip, "fps_num", 0) or 0)
    fps_den = int(getattr(clip, "fps_den", 0) or 0)
    if fps_num > 0 and fps_den > 0:
        return float(fps_num) / float(fps_den)
    return 24.0


def resolve_target_frame(
    primary_clip,
    target_clip,
    primary_frame,
    is_primary,
    sync_mode="time",
    frame_offset=0,
):
    max_primary = max(0, int(primary_clip.num_frames) - 1)
    clamped_primary = max(0, min(int(primary_frame), max_primary))
    max_target = max(0, int(target_clip.num_frames) - 1)
    if is_primary:
        return clamped_primary

    if str(sync_mode or "time").strip().lower() == "frame":
        base_target = clamped_primary
    else:
        primary_fps = resolve_clip_fps(primary_clip)
        target_fps = resolve_clip_fps(target_clip)
        base_target = int(round((clamped_primary / primary_fps) * target_fps))

    return max(0, min(base_target + int(frame_offset or 0), max_target))


def clamp_valid_primary_range(primary_clip, target_entries, start_frame, end_frame, sync_mode="time"):
    max_primary = max(0, int(primary_clip.num_frames) - 1)
    lo = max(0, min(int(start_frame), max_primary))
    hi = max(0, min(int(end_frame), max_primary))
    if lo > hi:
        lo, hi = hi, lo

    primary_fps = resolve_clip_fps(primary_clip)
    use_time = str(sync_mode or "time").strip().lower() != "frame"
    for entry in target_entries:
        if entry["isPrimary"]:
            continue
        clip = entry["clip"]
        offset = int(entry.get("frameOffset") or 0)
        max_target = max(0, int(clip.num_frames) - 1)
        if use_time:
            target_fps = resolve_clip_fps(clip)
            min_primary_for_target = max(0, int(math.ceil(((0 - offset) / target_fps) * primary_fps)))
            max_primary_for_target = min(max_primary, int(math.floor(((max_target - offset) / target_fps) * primary_fps)))
        else:
            min_primary_for_target = max(0, 0 - offset)
            max_primary_for_target = min(max_primary, max_target - offset)
        if min_primary_for_target <= max_primary_for_target:
            lo = max(lo, min_primary_for_target)
            hi = min(hi, max_primary_for_target)

    if lo > hi:
        return None
    return lo, hi


def _build_luma_stats_clip(clip, vs_module):
    fmt = getattr(clip, "format", None)
    color_family = getattr(fmt, "color_family", None)
    if vs_module is not None and color_family == vs_module.RGB:
        gray = clip.resize.Bilinear(format=vs_module.GRAYS, matrix_s="709")
    elif vs_module is not None:
        gray = clip.std.ShufflePlanes(0, vs_module.GRAY).resize.Point(format=vs_module.GRAYS)
    else:
        gray = clip
    return gray.std.PlaneStats()


def _itss_sample(rng, count, candidates, cdf, total_weight, is_valid_fn, max_attempts, on_sample_added, stop_predicate=None):
    if count <= 0 or not candidates or total_weight <= 0.0:
        return

    n_candidates = len(candidates)
    for j in range(count):
        if stop_predicate is not None and stop_predicate():
            break

        lo_val = j * (total_weight / float(count))
        hi_val = (j + 1) * (total_weight / float(count))
        tried_in_stratum = set()

        for _ in range(max_attempts):
            if stop_predicate is not None and stop_predicate():
                break
            u = rng.uniform(lo_val, hi_val)
            if cdf is None:
                idx = max(0, min(int(u), n_candidates - 1))
            else:
                idx = max(0, min(bisect_left(cdf, u), n_candidates - 1))
            candidate = candidates[idx]
            if candidate in tried_in_stratum:
                continue
            tried_in_stratum.add(candidate)

            if is_valid_fn(candidate):
                on_sample_added(candidate)
                break


def select_comparison_frames(
    video_outputs,
    primary_output_index,
    target_specs,
    start_frame,
    end_frame,
    normal_count=10,
    dark_count=0,
    light_count=0,
    picture_types=("B",),
    require_same_picture_type=True,
    skip_combed=False,
    sync_mode="time",
    seed=None,
    exclude_frames=None,
    max_attempts_per_frame=50,
    progress=lambda: None,
    vs_module=None,
):
    t0 = time.perf_counter()
    if primary_output_index not in video_outputs:
        raise RuntimeError(f"Primary output {primary_output_index} does not exist.")

    primary_clip = video_outputs[primary_output_index]
    if hasattr(primary_clip, "clip"):
        primary_clip = primary_clip.clip

    target_entries = []
    seen_indices = set()
    for spec in (target_specs or [{"outputIndex": primary_output_index, "frameOffset": 0}]):
        out_idx = int(spec["outputIndex"])
        if out_idx in seen_indices or out_idx not in video_outputs:
            continue
        seen_indices.add(out_idx)
        clip_obj = video_outputs[out_idx]
        clip = clip_obj.clip if hasattr(clip_obj, "clip") else clip_obj
        target_entries.append({
            "outputIndex": out_idx,
            "clip": clip,
            "frameOffset": int(spec.get("frameOffset") or 0),
            "isPrimary": out_idx == primary_output_index,
        })

    if not target_entries:
        target_entries.append({
            "outputIndex": primary_output_index,
            "clip": primary_clip,
            "frameOffset": 0,
            "isPrimary": True,
        })

    # Put primary first so early-exit checks primary before decoding secondary clips.
    target_entries.sort(key=lambda item: (0 if item["isPrimary"] else 1, item["outputIndex"]))

    frame_range = clamp_valid_primary_range(primary_clip, target_entries, start_frame, end_frame, sync_mode=sync_mode)
    if frame_range is None:
        return {
            "type": "comparisonFrameSelection",
            "frames": [],
            "requestedCount": int(max(0, normal_count) + max(0, dark_count) + max(0, light_count)),
            "selectedCount": 0,
            "probedCount": 0,
            "elapsedMs": round((time.perf_counter() - t0) * 1000.0, 1),
            "outputsMissingPictureType": [],
            "noPictureTypeMetadata": False,
        }

    lo_frame, hi_frame = frame_range
    normal_count = max(0, int(normal_count or 0))
    dark_count = max(0, int(dark_count or 0))
    light_count = max(0, int(light_count or 0))
    max_attempts = max(5, min(500, int(max_attempts_per_frame or 50)))

    allowed_types = {
        pt for pt in (normalize_picture_type(x) for x in (picture_types or ()))
        if pt in VALID_PICTURE_TYPES
    }
    if not allowed_types:
        allowed_types = set(VALID_PICTURE_TYPES)

    should_check_pict = (len(allowed_types) < 3) or (bool(require_same_picture_type) and len(target_entries) > 1)
    should_check_combed = bool(skip_combed)

    rng = random.Random(seed) if (seed is not None and str(seed).strip() != "") else random.Random()
    used_frames = {int(f) for f in (exclude_frames or ())}
    primary_metadata = {}
    probed_cache = {}
    outputs_missing_pict = set()
    probed_count = 0
    consecutive_all_missing_pict = 0
    no_pict_metadata = False

    def probe_frame(primary_n):
        nonlocal probed_count, consecutive_all_missing_pict, no_pict_metadata
        if primary_n in probed_cache:
            return probed_cache[primary_n]

        probed_count += 1
        output_types = {}
        present_types = []
        combed_hit = False

        for entry in target_entries:
            target_n = resolve_target_frame(
                primary_clip,
                entry["clip"],
                primary_n,
                entry["isPrimary"],
                sync_mode=sync_mode,
                frame_offset=entry["frameOffset"],
            )
            if entry["isPrimary"] and target_n in primary_metadata:
                raw_pict, combed_val = primary_metadata[target_n]
            else:
                with entry["clip"].get_frame(target_n) as frame:
                    raw_pict = frame.props.get("_PictType")
                    combed_val = frame.props.get("_Combed", 0)
            pict = normalize_picture_type(raw_pict)
            if pict is None:
                outputs_missing_pict.add(entry["outputIndex"])
            else:
                output_types[str(entry["outputIndex"])] = pict
                present_types.append(pict)

            if should_check_combed:
                try:
                    combed_hit = int(combed_val) != 0
                except Exception:
                    combed_hit = bool(combed_val)

            progress()

            if combed_hit:
                result = (False, None, output_types)
                probed_cache[primary_n] = result
                return result

            if should_check_pict and pict is not None:
                if pict not in allowed_types:
                    result = (False, None, output_types)
                    probed_cache[primary_n] = result
                    return result
                if require_same_picture_type and len(present_types) > 1 and present_types[-1] != present_types[0]:
                    result = (False, None, output_types)
                    probed_cache[primary_n] = result
                    return result

        if should_check_pict:
            if not present_types:
                consecutive_all_missing_pict += 1
                if consecutive_all_missing_pict >= 12 and len(outputs_missing_pict) >= len(target_entries):
                    no_pict_metadata = True
                result = (False, None, output_types)
                probed_cache[primary_n] = result
                return result
            consecutive_all_missing_pict = 0

        primary_pt = output_types.get(str(primary_output_index)) or (present_types[0] if present_types else None)
        result = (True, primary_pt, output_types)
        probed_cache[primary_n] = result
        return result

    selected_entries = []
    luma_by_frame = {}

    def make_validator(category):
        def is_valid(rnum):
            if rnum in used_frames:
                return False
            if not (should_check_pict or should_check_combed):
                return True
            ok, _, _ = probe_frame(rnum)
            return ok

        def on_added(rnum):
            used_frames.add(rnum)
            if rnum in probed_cache:
                _, primary_pt, output_types = probed_cache[rnum]
            elif should_check_pict or should_check_combed:
                _, primary_pt, output_types = probe_frame(rnum)
            else:
                primary_pt, output_types = None, {}
            selected_entries.append({
                "frameNumber": int(rnum),
                "category": category,
                "primaryPictureType": primary_pt,
                "outputPictureTypes": output_types,
                "lumaAverage": round(float(luma_by_frame[rnum]), 4) if rnum in luma_by_frame else None,
            })

        return is_valid, on_added

    candidates = range(lo_frame, hi_frame + 1)
    uniform_total = float(len(candidates))

    if normal_count > 0 and not no_pict_metadata:
        is_valid, on_added = make_validator("random")
        _itss_sample(
            rng,
            normal_count,
            candidates,
            None,
            uniform_total,
            is_valid,
            max_attempts,
            on_added,
            stop_predicate=lambda: no_pict_metadata,
        )

    if (dark_count > 0 or light_count > 0) and not no_pict_metadata:
        dur = hi_frame - lo_frame + 1
        avg_fps = resolve_clip_fps(primary_clip)
        duration_sec = max(1.0, dur / max(1.0, avg_fps))
        heuristic_candidates = int(avg_fps * (duration_sec ** 0.5) * 0.5)
        min_needed = max(40, (dark_count + light_count) * 10)
        num_candidates = min(dur, max(min_needed, min(240, heuristic_candidates)))

        brightness_pool = set()
        _itss_sample(
            rng,
            num_candidates,
            candidates,
            None,
            uniform_total,
            lambda rnum: rnum not in brightness_pool,
            min(max_attempts, max(10, num_candidates)),
            brightness_pool.add,
        )
        frames_to_check = sorted(brightness_pool)

        if frames_to_check:
            stats_clip = _build_luma_stats_clip(primary_clip, vs_module)
            avg_levels = []
            for fnum in frames_to_check:
                with stats_clip.get_frame(fnum) as frame:
                    avg = float(frame.props.get("PlaneStatsAverage", 0.5))
                    primary_metadata[fnum] = (frame.props.get("_PictType"), frame.props.get("_Combed", 0))
                avg_levels.append(avg)
                luma_by_frame[fnum] = avg
                progress()

            if dark_count > 0 and not no_pict_metadata:
                dark_weights = [asymmetric_gaussian(level, *DARK_CURVE_PARAMS) for level in avg_levels]
                dark_cdf, dark_total = build_cdf(dark_weights)
                is_valid, on_added = make_validator("dark")
                _itss_sample(
                    rng,
                    dark_count,
                    frames_to_check,
                    dark_cdf,
                    dark_total,
                    is_valid,
                    max_attempts,
                    on_added,
                    stop_predicate=lambda: no_pict_metadata,
                )

            if light_count > 0 and not no_pict_metadata:
                light_weights = [asymmetric_gaussian(level, *LIGHT_CURVE_PARAMS) for level in avg_levels]
                light_cdf, light_total = build_cdf(light_weights)
                is_valid, on_added = make_validator("light")
                _itss_sample(
                    rng,
                    light_count,
                    frames_to_check,
                    light_cdf,
                    light_total,
                    is_valid,
                    max_attempts,
                    on_added,
                    stop_predicate=lambda: no_pict_metadata,
                )

    selected_entries.sort(key=lambda item: item["frameNumber"])
    elapsed_ms = round((time.perf_counter() - t0) * 1000.0, 1)

    return {
        "type": "comparisonFrameSelection",
        "frames": selected_entries,
        "requestedCount": normal_count + dark_count + light_count,
        "selectedCount": len(selected_entries),
        "probedCount": probed_count,
        "elapsedMs": elapsed_ms,
        "outputsMissingPictureType": sorted(outputs_missing_pict),
        "noPictureTypeMetadata": no_pict_metadata,
    }
