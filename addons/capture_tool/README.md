# capture_tool — module contract

Photo and clip capture for playtest evidence and YouTube: stills, rolling
clips, HUD hiding, state tags in filenames. Graph rules:
[../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `CaptureTool` (CanvasLayer): drop it in the scene; photo/record inputs
  and output paths are configured on the node. Hosts read its state to
  hide HUD/readouts while capturing.
- `AviWriter`: the clip encoder behind it; hosts should not need it
  directly.
- `AngleRig` (CanvasLayer): eight views of one subject from the same
  frame, as for 3D modelling reference: front, back, both sides and the
  four 3/4 views. See below.

## Dependencies

- May reference: **no other addon.** Godot + BCL only.
- Forbidden: every other addon namespace and any `demo/` type. Capture
  must work in any host scene, so it observes through the tree/signals
  the host offers, never by reaching into game classes.

## Test

`tests/capture_test.tscn` covers headless-testable behavior: node
defaults, input-action binding, HUD hide/restore, output folder,
headless photo/record refusal, and `AviWriter` file bytes (RIFF/MJPG/
index patching). Still manual (needs a display): actual photo/clip
pixels, ffmpeg mp4 conversion, `Saved` on a real save — take a photo
and a clip in the demo and verify the files land and open.

```sh
godot --headless --fixed-fps 60 --path . res://tests/capture_test.tscn
```

## Changing this module

Keep the host surface tiny: node + signals + files on disk. New capture
modes (replay buffer, comic export) start as output-format additions
behind the same node, not new host wiring.

## Recorder export options (2026-12-26)

Recorder button opens options, persisted to `user://capture_tool.cfg`:
resolution 480/720/1080, fps 24/30/60, quality Low/Medium/High, format
MP4 (ffmpeg, hard `-maxrate` ceiling) or AVI (MJPEG), max file MB
(default 23), auto-split on/off (default on: sequential `_001`, `_002`...
each <= cap, no dropped frames at the cut), input overlay on exported
frames (default on), multi-cam main+top+side split-screen (default off;
two extra viewport renders while recording). Panel shows MB/min estimate
and split interval before recording; saved message lists actual sizes.
Defaults: 720p30 Medium MP4, ~30 MB/min, split every ~42 s at 23 MB.

Mark key (M) timestamps a bug moment; MP4 export centers +-5 s on it
(AVI writes a `.mark.txt`). Every clip writes `<clip>.replay.json`:
inputs + seed + version + 5 s state checkpoints (host `Seed`/`Checkpoint`
hooks); `PlayReplay(path)` re-injects inputs in-engine, `StepReplay()`
advances one frame for paused inspection. Bug bundle (F10) zips clip
part(s) + replay + `godot.log` + screenshot + `state.json`.

## Eight views at once

`AngleRig.On(node)` covers the window with a 4 x 2 grid of the node, each
view named by the subject's own left and right. No perspective, a plain
backdrop, and walls more than `Depth` (3 m) away are left out; set
`Backdrop = null, Depth = 0` to keep the level in view. `Size` is the
height of a view in metres, `Turn` makes the views turn with the body,
`Focus` centres on something else (hips in a ragdoll, a pair fighting).
`await rig.Still(folder, name)` saves the sheet and each view as PNG.

```sh
tools/film.sh angle_film sword /tmp/out        # also stand, run, jump, backflip, ledge, climbdown, vault
```

writes `sword.mp4` (the grid), a clip of each view and the stills. It
films any scene in `tests/` that puts up an `AngleRig` and prints
`FILM <first frame> <last frame>`; `tests/AngleFilm.cs` is the example.
