# WIP professions: Sword-rider + Literal Trickster

Two new Professions, built 2026-12-26 from the locked plan. They live only
in the fenced WIP bay south of the stat yard in the training range — never
in the dungeon/Chapter 1. The gate strips dungeon/loan gear, stations are
tagged EXPERIMENT/PROMISING/PARKED, bail is tumble + station reset with no
injury, and landings read clean/sketchy/bail as text only (no scoring yet).

There is no separate profession system in the repo, so a profession is a
ClassKit labelled as a profession (`ProfessionRegistry`), grouped under
"Professions (WIP)" in the skill book and selectable like a class. The two
are independent modules with no combined combos:

- `addons/parkour_classes/professions/sword_rider/` — Sword-rider core
  (back-slot state machine, Flick-It detector, landing judge) + kit.
  Magical normal-size sword, NOT summonable: drawn from and sheathed to the
  back slot, mid-air deploy allowed, bail leaves it in the world (walk over
  it to sheathe). Ride/carve/mana-pulse, ~8.5 m/s at Agility 8. Tricks:
  ollie (RS flick up) and kickflip (RS flick up+corner) only.
- `addons/parkour_classes/professions/trickster/` — Literal Trickster core
  (butterfly kick phase/spin/landing) + kit. One move, expression only, no
  hitbox: jump + RB, left stick steers spin, ~0.7 s / ~3 m at Agility 8,
  procedural pose (mocap later).
- `demo/wip/` — the bay and the two world controllers that drive the player
  root inside the fence. Outside the fence both are inert.

Animations are procedural key poses in the shared `PoseClips` system
(`PoseClips.Wip.cs`, no imported assets), scrubbed by mechanic phase from the
controllers via `DemoPlayer.WipClip/WipClipAt`: sword deploy (reach to back,
draw overhead, toss flat, step on), riding stance with balance sway, carve
lean left/right, mana-pulse crouch, ollie (crouch/pop/tuck/absorb), kickflip
(flick/tuck/catch/absorb), dismiss (step off, kick hilt up, sheathe), bail
flail/tumble/get-up, and the butterfly kick (windup, takeoff, horizontal
leg-scissor spin, absorb into run). Foot planting (`StepFeet`) is suspended
while a WIP clip owns the pose.

System toggle: `wip-professions` (default on, needs Classes, restart to
apply). Off, the bay is not built.

Deferred (PARKED board in the bay): grind/manual/grabs, scoring, sword size
variants, butterfly-kick combat, mocap, keyboard/mouse Flick-It, any dungeon
use. Graduation needs Michael's feel rating + a named dungeon use + smoke
tests outside the yard.

Tests: `res://tests/wip_professions_test.tscn` (cores, registry, driven bay
pass, segregation). Capture: `res://tests/wip_capture.tscn -- --out=<dir>`.
