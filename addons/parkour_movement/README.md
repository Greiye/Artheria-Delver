# parkour_movement — module contract

Reusable Godot 4 C# parkour: one agility rating (1–20, 8 = normal) sets
speed, air control, maneuver duration, grip, and which maneuvers unlock.
See the root README for the maneuver/agility tables and install steps.
Graph rules: [../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `ParkourMotor` (Node, partial class across `movement/`, `climbing/`,
  `parkour/`, `freerunning/`, `magic/`): add as a child of your
  `CharacterBody3D`, set `Body`/`Collider`, call
  `Step(delta, velocity, wishDir)` before `MoveAndSlide()`.
  `CancelAll()` after teleport/respawn.
- `ParkourAgility` (Resource, `Rating`) and `AgilityTable` — the single
  source of truth for per-rating numbers. Tune there, nowhere else.
- `MoveSet` layers + `Motor.AlsoAllow` / `Motor.NeverAllow` per maneuver;
  switches `AllowMagic`, `AttemptBeyondSkill`, `LimitedGrip`,
  `ClumsyMovement`, `UseStamina`.
- `LimbDrag` (CanvasLayer, off until `Enabled`): in limb climbing, drag a hand
  or foot onto a hold with the mouse. It drives `ParkourMotor.DragLimb` and
  `DragTo`, which any other pointer can set as well.
- Events on the motor (`Dashed`, `MantleStarted`, `Rolled`, `Landed`,
  `Hurt`, …) are the animation/sound/camera interface. Host owns the
  controller and animation; the motor never reaches into them.
- Support nodes, all optional: `ParkourCamera`, `ParkourRagdoll`,
  `MoveSounds`, `SlowMotion`, `ZipLine`, `ButtonMap`/`PadButtons`,
  `MoveList` (menu data).
- Limb climbing holds may move: whoever is on one rides along, limb by limb. Give a
  hold the metadata `faces` when no wall is behind it; its +Z is then the way out.
  `KeepClear` lets the host push the body out of what it climbs, `LimbButtons` off
  frees the four limb buttons.
- Ragdoll joints keep to human ranges of motion (`ParkourRagdoll.Legal`).
  `ParkourRagdoll.JointForced(joint, degrees)` tells when the ground or a hold
  bent one at least 15° past its range, e.g. `"Left knee", 32`. Nothing uses it
  yet; it is meant for injuries.

The demo binds queued locomotion actions in `project.godot`: RT vaults
whatever it is held into and charges plyo jumps, RB held in the air gives the
right stick to the body (and retains its grounded flip behavior), and B
buffers a recovery roll or a context-sensitive dive roll. The prime has a
0.15-second lead-in; a long hold charges as well, but one spent on a vault
builds no jump until it is let go. Release returns
`StepResult.PlyoJump` plus nonlinear `PlyoChargeScale` for the host's jump
impulse. The right stick is the camera's in the air and on a ledge unless RB is
held. P toggles the live input
visualizer; T hides and restores the HUD. Right-stick air torque is blended
into the existing procedural model rotation, while D-pad down switches its
vertical axis to follow-distance adjustment. N toggles low-speed precision
movement.

With `ManualPower` on (any class while its weapons are away), a charged jump is by hand: the
meter (`PowerMeter`) picks the speed, 1.2 to 2.95 m/s from a standstill and up
to 2 m/s more at a run, the stick picks the way, and nothing aims for you. `AimedJumps` keeps the plain jump button aiming at
posts and beams; the Parkour class turns that off.
Holding RT while pressing Y at a wall gives the tic-tac the same power, and the
stick aims it. A turn started in the air goes on: a tuck speeds it up, opening
out slows it. `LandingJudged` reports each landing as clean, sketchy (a
stumble) or a bail (limp). `StrictLandings`, off by default, narrows the
angles, stops turns from levelling out, and asks for a timed roll after a drop.

Parkour and Gymnast are non-combat classes (`ClassKit.NonCombat`): they never
draw or lock on. Every other class has these controls until it draws; then its
own buttons take over, and on foot RT no longer draws (LT and R3 do). Without a class movement is simple and
automatic: vaults and rolls come by themselves.

To avoid simultaneous legacy actions, freerun mode moves to D-pad up
(tap; holding it uses a health kit),
ragdoll to D-pad left, and slow motion remains on keyboard X. Ragdoll, mode,
and camera controls yield while the Bard is playing, when the class owns the
D-pad. RT prime is disabled when a weapon or a prop in reach owns the trigger, and
like spin in combat.
This demo does not contain retargeted locomotion mocap or a distinct lower-limb
collision capsule, so it cannot implement mocap root blending, finger micro-IK,
or penetration-depth-based leg stumble detection. Existing wall crash,
stumble, balance, and bar-swing systems remain the available feedback and
physics paths. Precision mode caps grounded free-movement speed and tightens
the existing beam-balance movement; beam detection itself remains automatic,
and there is no separate rail-transfer/lache pendulum solver. The input
visualizer is live, but pad labels only switch manually between Xbox and
Nintendo layouts: there is no controller-identity detection, DualShock glyph
set, tutorial glyph registry, or Core/Vault/D-pad/Skill Library pause-menu
layout to extend.

### Worn: the rope and the gloves

Both are off until the host puts them on, so nobody has them by nature.

`RopeWorn` gives a line thrown at real geometry (static bodies, CSG, grid maps). In the air, hold `RopeAction`
(demo: RT, left mouse) to swing and let go on the way up: early throws forward,
late throws up, and good timing (`RopeReleased`, 0 to 1) builds `RopeFlow`, which
raises the top speed from `RopeCruise` (12.7 m/s) to `RopeBoost` (16.8). Held on, it goes
from line to line at a lower gain. Pushing hard to one side where a wall ends takes hold of its
corner and goes round it. `PullAction` (LT, right mouse) pulls to `PullTarget`,
the ledge under the view; jump within 0.3 s before or 0.2 s after landing to launch
off it. The host sets `RopeAllowed`, `RopeEye` and `RopeAim`, and turns its view by `ViewTurn`.
While the line can still catch, a long fall doesn't go limp until 5 m from the ground.

`GripsAnyWall` lets limb climbing hold bare walls: jump at one, or push into it in the
air, then climb any way, round corners and over the top, without tiring.

In the demo they are the Grapple Line and the Climbing Gloves, on the items page of the weapon
wheel and under Movement in the pause menu. Try them at "Rope course" in the start menu.

## Dependencies

- May reference: **no other addon.** Godot + BCL only.
- Forbidden: `ParkourWeapons`, `ParkourClasses`, `WeaponCrafting`,
  `BuildingModule`, `CaptureTool`, `AgentAi`, and any `demo/` type.
  Weapons/classes build on this module, never the reverse. If combat
  needs a movement hook, add an event or a `Step` result field here.

## Test

```sh
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/gymnastics_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/wall_grab_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/feel_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/button_map_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/locomotion_input_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/parkour_kit_test.tscn
```

## Changing this module

Interface-first: new maneuvers start as a `Maneuver` enum value +
`AgilityTable` row + motor event, then the partial-class implementation
in its layer folder. Layers compile together — switch them off with
`MoveSet`, never delete a layer folder to slim a build. List old -> new
for every agility-table number you touch.
