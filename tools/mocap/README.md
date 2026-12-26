# Mocap boxing pipeline

> STATUS 2026-12-26: PARKED / EXPERIMENTAL. Michael: video-mocap result
> "just not good" — retain reusable system/assets, use free motion assets
> for now, revisit later. Primary boxing motion = free CMU fighter clips
> on soldier.glb (box_jab/cross/hook/uppercut/stance; see
> demo/mocap/CREDITS.md). Pipeline/curves/PhysicsBag/comparison tooling
> retained; Shift+1-4 in demo scene plays parked mocap curves.

Video of boxing (bag/shadow) -> pose landmarks -> segmented punches -> keyframe
curves the game plays (`demo/mocap/curves.json`, `MocapCurves.cs`).

## Add more videos

1. Drop the video in `~/workspace/user/mocap-inbox/` (any mp4/mov).
2. Make a small proxy first (inference is CPU-bound; 1080p is ~10x slower):
   `ffmpeg -i IN.mp4 -vf scale=640:360 -an -c:v libx264 -preset veryfast proxy.mp4`
3. Run:
   `~/.venv-mocap/bin/python tools/mocap/mocap_boxing.py proxy.mp4 --out out/ --overlay --overlay-video ORIGINAL.mp4`
4. Check `out/report.json` (detection rate, punch counts) and `out/overlay.mp4`
   (FULL 33-landmark skeleton over the real video, left cyan / right orange,
   occluded limbs faded, WINDUP/STRIKE/RECOVER phase + timestamp — verify
   labels match what you threw).
5. Merge best curves: `python3 tools/mocap/merge_curves.py demo/mocap/curves.json out1/ out2/ ...`
   (scores confidence + full-body visibility + windup pullback, records source),
   then run `tests/mocap_boxing_test.tscn`. Recompute curves from existing
   landmarks without inference: `--from-landmarks --out DIR`.

## Capture tips for clean data

- Side-on or 3/4 view, full body in frame, plain background, good light.
- One punch type per clip at first, slow pass then full speed.
- Bag between camera and body occludes the far arm — shoot from the punching side.
- Full body retargets: legs/feet/head/guard from image-space channels,
  visibility-masked; feet in frame = better leg data.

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

Outputs: `landmarks.json` (all 33 landmarks/frame + visibility, null when
undetected — never invented), `punches.json` (type/side/window+windup+peak
timestamps/confidence/features), `curves.json` (best example per type:
full guard->windup->peak->recovery window, 25 keys, REAL source duration,
windup_t/peak_t phase markers, hip shift/load + twist build-up, full-body
channels: both arms, knee/thigh/ankle/heel-lift/foot-yaw per leg, stance,
spine lean, shoulder/hip roll, head bob/weave/turn, shrug, visibility),
`report.json`. Game plays curves at real timing and strikes the physics
bag at peak_t with impulse from captured wrist speed.
Classification heuristics: left straight=jab, right straight=cross, sideways
arc + bent elbow=hook, upward rise=uppercut, low wrist=body shot.
