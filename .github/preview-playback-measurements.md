# Preview playback measurements, 2026-12-12

Windows x64 Debug, VapourSynth R82, FLOWENCODE_PREVIEW_TRACE=1. The baseline was
d205357 with the same trace points added. Each run used the WinUI preview window
with isolated application data. No timing assertions are part of the tests.

| Input | Mode | Scheduler | Frames | fps | Interval P50/P95 (ms) | Seek P50/P95 (ms) |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Light | Single | Timer | 75 | 21.49 | 46.10 / 50.73 | 14.04 / 14.52 |
| Light | Single | Stopwatch + prefetch | 83 | 24.04 | 45.77 / 48.36 | 11.03 / 11.77 |
| Light | Wipe | Timer | 75 | 21.55 | 46.48 / 48.89 | 25.70 / 26.49 |
| Light | Wipe | Stopwatch + prefetch | 83 | 23.99 | 46.28 / 48.22 | 18.00 / 20.63 |
| Heavy | Single | Timer | 74 | 21.50 | 46.60 / 49.04 | 27.85 / 28.34 |
| Heavy | Single | Stopwatch + prefetch | 83 | 24.16 | 46.09 / 47.69 | 23.40 / 24.03 |
| Heavy | Wipe | Timer | 39 | 11.23 | 91.79 / 97.34 | 55.87 / 60.12 |
| Heavy | Wipe | Stopwatch + prefetch | 83 | 24.23 | 45.73 / 48.27 | 30.11 / 31.59 |

Use a 300-frame 1920×1080 YUV420P10 BlankClip at 24 fps. Output A is the
source and B is std.Invert(source). For the heavy case apply four passes of
std.BoxBlur(hradius=4, vradius=4) to each output before set_output.
Start at frame 0, wait 200 ms and play for 3.5 s. Sort successful playback
records by presentMs. Divide the count of intervals by elapsed seconds between
the first and last submissions. These timestamps measure application frame
submission after ApplyDisplayedFrame, without compositor or display feedback.
After pausing and draining outstanding work, time RequestFrameAsync for frames
198, 102, 236, 171 and 87. Seek percentiles use only five observations per run.
Results reflect a single local run with synthetic sources.
