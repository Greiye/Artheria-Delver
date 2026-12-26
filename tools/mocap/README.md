# Mocap boxing pipeline

Video of boxing (bag/shadow) -> pose landmarks -> segmented punches -> keyframe
curves the game plays (`demo/mocap/curves.json`, `MocapCurves.cs`).

## Add more videos

1. Drop the video in `~/workspace/user/mocap-inbox/` (any mp4/mov).
2. Make a small proxy first (inference is CPU-bound; 1080p is ~10x slower):
   `ffmpeg -i IN.mp4 -vf scale=640:360 -an -c:v libx264 -preset veryfast proxy.mp4`
3. Run:
   `~/.venv-mocap/bin/python tools/mocap/mocap_boxing.py proxy.mp4 --out out/ --overlay`
4. Check `out/report.json` (detection rate, punch counts) and `out/overlay.mp4`
   (skeleton + punch labels — verify labels match what you threw).
5. Copy best `curves.json` entries into `demo/mocap/curves.json` (keep the
   higher-confidence example per punch type), run `tests/mocap_boxing_test.tscn`.

## Capture tips for clean data

- Side-on or 3/4 view, full body in frame, plain background, good light.
- One punch type per clip at first, slow pass then full speed.
- Bag between camera and body occludes the far arm — shoot from the punching side.
- Legs only retarget if feet stay in frame; current curves are upper-body + bounce.

## Setup (once)

```
python3 -m venv ~/.venv-mocap
~/.venv-mocap/bin/pip install mediapipe opencv-python-headless numpy
curl -L -o tools/mocap/pose_landmarker_lite.task \
  https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/1/pose_landmarker_lite.task
```

Linux note: MediaPipe needs `libEGL.so.1` + `libGLESv2.so.2` (packages
`libegl1`, `libgles2`). If apt has no candidate, extract the .debs from
archive.ubuntu.com and set `LD_LIBRARY_PATH` to their lib dir.

Outputs: `landmarks.json` (per-frame joints + visibility, null when undetected —
never invented), `punches.json` (type/side/timestamps/confidence/features),
`curves.json` (best example per type, normalized keys), `report.json`.
Classification heuristics: left straight=jab, right straight=cross, sideways
arc + bent elbow=hook, upward rise=uppercut, low wrist=body shot.
