# Artheria : Delver
(Artheria-Delver on Github)
Formerly Parkour-Movement

## Artheria : Delver
This game used to be a parkour module for my games. It has since grown out of that scope and is now the Godot Version of my game.
Modules and their dependency rules: [MODULES.md](MODULES.md) — read it (and the module's own README contract) before changing an addon.
I plan on adding on many more modules until I get the game that I want.


## Agility Ratings 1-20
Number and Quality of Maneuvers depend on agility stat
Source of truth: `addons/parkour_movement/AgilityTable.cs`.

## Maneuvers
 Vault (speed, step, kong, lazy, window dive)
Ledge grab, hang, shimmy, 
Beam balance 
Crouch, crawl, prone 
Zip line
Mantle
Floor Slide
Pole climb
Precision jump 
Bar swing, pipe hang
Roll (landing)
Run up a wall
Wall kick
Cat leap
Tic-tac
Corner swing
Ledge jump
Wall run 
Magical Air dash
Round-off
Wallspin
Cartwheel
Handstand, walking on the hands
One-handed cartwheel; kip-up
Front handspring
Backflip, also off a wall; chained backflips
Front flip, vault flip
Flyaway off a bar
Side aerial, Side Aerial Tuck
Side Aerial Tuck off Wall
Webster
Twist

## Maneuver Timing Cadence
The agility speed curve is nonlinear: the low-to-mid range is compressed and slow, in the mould of *Legacy of Kain: Soul Reaver*, and speed lives at high agility, which stays very fast. At agility 8 maneuvers take ×1.18 their base time (mantle 0.77 s, landing roll 0.71 s, ledge climb 1.30 s), the demo run is 5.06 m/s and sprint 7.19 m/s; at agility 20 the mantle is 0.23 s, run 7.48 m/s and sprint 9.50 m/s, as fast as before. The dash, slide time, wall-run time and input forgiveness are not stretched, so distances and stations keep their shape. Speed is a playstyle, not a mandate: rating 8 is fully viable on its own, and high agility is expression, never a requirement. `CadenceScale` and `PaceScale` on the motor (under **Timing**, both 1.0 by default) let a host game stretch durations or pace further. The reasoning, the old-vs-new numbers, and how the timing compares with other games are in [docs/timing-cadence.md](docs/timing-cadence.md).

## Default for all classes: movement and climbing only
### Three Locomotion Styles
- Default. Walk, Run, take the stairs like a normal person. You climb things slowly and intentionally with the limb climb system, hand by foot.
- Parkour. It focuses on the fastest way to get from point A to B. There is no style involved with this. 
- Free Running. This is parkour, but with style being a prority.
| Layer | Moves |
| Movement (always on) | Walk, run, sprint, jump, step up, crouch, prone, falling and landing, ragdoll |
| `Climbing` | Mantle, ledges, ledge jump, drop to hang, poles, bars, pipes, zip lines |
| `Parkour` | Vaults, slide, slide-hop, roll, dash, lunge, wall kick, wall run, running up a wall, tic-tac, corner swing, cat leap, precision jump, balance, squeezing, momentum |
| `Freerunning` | Flips, wallspins and the free-running toggle |

## Limb climbing
Off by default (`LimbClimbing`). Jump at a wall with holds or small ledges on it to take hold with hands and feet. Pushing moves whichever limb lags behind most; holding a limb's button moves that one alone, and letting go puts it down. Jump springs up, slide lets go. Bare wall can't be held. Anything that sticks out about 2 cm or more counts as a small ledge (`LedgeQuality`); for other holds, put `Node3D`s in the group `climb_hold`, with an optional `quality` metadata of 0–1. `demo/ClimbingWall.cs` builds a climbing wall this way, with three routes: big holds and ledges, thin ledges and a crack round a bare panel, and small poor holds with one good ledge to rest on. The hands tire faster the less the feet carry and the poorer the holds are.

## Props
Bottles, stools, chairs, boxes, crates and barrels to pick up, and tables and cabinets that are too big to lift. All of them break, into pieces cut from their own mesh round the spot that was hit. Some stand in the yard by the start.

## Tavern campaign
The first campaign, with any class: walk in from the street, through the taproom to the back room, where the door shuts and enemies come out of the two side dens in waves. Beat them all and the next door opens on the landlord, Big Bram, a third bigger than the rest, who calls for help at half health. Beat him to win. Down in a fight, the same wave or the boss starts over in that room.

## Many Fighting Styles aka Classes and Professions

## Choose and Build your own fighting style 

## Weapons

### Weapon crafting
`addons/weapon_crafting/` needs only `WeaponFamiliarity.cs` from `parkour_weapons`: pull a handle to length, whittle it or a club head, knap a flint blade or groove a hammerstone, and bind them. Or pull and string a bow. The **Weapon crafting** module opens its workshop (`demo/Workshop.cs`). `WeaponBench.Heard` names the sound of each thing done at it.

### Weapon Familiarity


# Locomotion Props and Abilities
## Ledges
Jump at a ledge while holding toward it to grab it. Then left or right shimmies, jump climbs up (or jumps to the ledge above if there's no room on top), jump with left or right leaps to the next ledge, jump while holding away leaps off, and slide drops.

Ledges are found from the level's geometry, so nothing needs marking up. To allow only some, set `ClimbableGroup` and put those colliders in that group. `HandIK` (a `SkeletonModifier3D`) and `LedgeHands` plant the hands; `demo/SoldierAnimator.cs` shows the setup. `HandIK` can also reach for pickups or doors.

**Drop to hang:** press slide just before running off an edge to turn round and climb down to a hang. Sprinting (`DropDownMaxSpeed`) goes over the edge instead.

**Cat leap:** jump while running at a gap whose far top is out of reach, and the hands catch its edge.

## Vaulting and running up walls
The vault suits the approach (`motor.Vault`): a foot on top at a walk, one hand at a run, both hands and a dive at a sprint over something big, sideways when coming in at an angle, and a dive through a window. In free-running mode it is a front flip, or a spin at an angle.

**Tic-tac:** jump while running at a wall at a slant. One step on it springs you up and away, onto a ledge if there is one that way.

**Corner swing:** run along a wall, steer into it and jump just before its corner. A hand hooks it and you come round at the same speed.

**Tight gaps:** walk into a gap 0.38–0.75 m wide to edge through sideways.

With `AutoVault` on (off by default), running at a low obstacle is enough to vault it from rating 12 (`AutoVaultRating`). Jump while running at a low, thin obstacle to vault it. Jump while running straight at a tall wall to take a few steps up it, then grab the top, or press jump again to kick off.

Round and sloped obstacles work too: logs, slanted blocks, and curved ledges you can shimmy around. Slopes under 45° are simply walked up.

## Skidding and turning on the spot
Letting go at a run skids to a halt, about a step from a run and two from a sprint, longer at low agility. Pulling straight back skids, swings round and runs the other way. Steering aside, jumping or any other move cuts it short, and it never slides over an edge. It stays off in first person and while aiming, where stopping exactly matters more. `SkidToStop`, `SkidMinSpeed`, `SkidBaseDuration` and `SkidPerSpeed` tune it; `IsSkidding`, `SkidProgress` and `SkidReversing` drive animation.

Standing still, the character keeps their feet planted while the camera goes round, and steps round after it past about 70° (`TurnInPlaceAngle` and `TurnInPlaceTime` on `demo/SoldierAnimator.cs`). `StepFeet.Turn` does the footwork on any rig that `HandIK` works with.

## Starts, landings and footing
- **Starts:** the back foot shoves off and speed builds over about 0.2 s, less with agility (`EaseStarts`, `StartBaseDuration`). Not in first person or while aiming.
- **Landings:** the knees give by how hard the landing was. Above 6.5 m/s without a roll, the next steps are slow too (`HeavyLandings`, `HeavyFallSpeed`). `Landed` gives the hardness, 0–1.
- **Footing:** `StepFeet` plants each foot on slopes, stairs and kerbs, tilts it to the ground and lowers the hips to reach. Lower the model by `HipDrop` and give the total back in `Dropped`, as `demo/SoldierAnimator.cs` does. `FitGround` turns it off.

- **Planted feet:** walks and runs play at the pace their feet were made for (`PoseClips.GaitSpeed` measures it from the clip), and `StepFeet` holds each foot where it came down until it lifts, so it doesn't slide. `LockFeet` turns it off.

## Move hints
A small diamond marks the ledge, wall or post that pressing jump would use: white when it is within the character's agility, amber when it is beyond them and may fail. It only shows; the move still takes the press. Nothing is marked for plain jumps or in free-running mode, where jump means a flip.

Add a `MoveHint` node and set its `Motor`, or call `motor.Peek()` for the move, the point and whether it is safe, and draw your own. Switch it off with **Move hints** in the pause menu, or `Enabled`.

## Vault, wall-climb and aerial poses
`PoseClips.AddTo(player, skeleton)` builds these animations in code for any Mixamo-style skeleton facing +Z: speed, lazy, kong and step vaults, running up a wall, side aerial, round-off and wallspin. Each lasts one second, so play it at 1 / duration. A clip of the same name already in the player is kept, so your own animations replace them one at a time.

## Stamina
Sprinting and hard moves use stamina; standing still brings it all back in 5 s, running in about 15. It is **forgiving**: no move is ever refused or fails because of it. Out of breath, a sprint drops to a fast run until a third has come back. A fresh sprint lasts about 9 s at agility 1, 20 s at 8 and 60 s at 20.

Turn it off with **Stamina** in the pause menu, or `UseStamina`. `StaminaUse`, `SprintSeconds` and `StaminaRecovery` tune it, `Tire(0.1f)` spends some from your own code, and `Stamina`, `IsWinded`, `Exertion`, `Winded` and `CaughtBreath` report it. `StaminaMeter` draws the bar, which hides when full.

# Small Details that add up to a whole.
## Looking, breathing, sound and impact
- **`UpperBody`** turns the head, neck and chest toward `ViewDirection`, glances up at a wall ahead, and breathes harder the more tired they are. Add it to the skeleton before any `HandIK`. Set `Attention` to 0 while aiming or in first person.
- **`MoveSounds`** plays footsteps when a foot really comes down, landings, slides, cloth, grabs, hands along ledges, bars and pipes, stumbles, crawling, zip lines, wind, effort and tired breathing. Set metadata `surface` on a collider or its parent to `stone`, `metal`, `wood`, `grass`, `gravel` or `wet`. `Played` gives each sound's name and place, e.g. for guards to hear. `Voice` and `Wind` turn those two off. The motor doesn't make the jump itself, so call `Play("jump")` when your controller does. `PlayFor(someone, "step_stone")` gives others footsteps too.
  - The recordings are in `addons/parkour_movement/sounds`, all CC0 (see its `CREDITS.md`). Each sound picks from numbered takes (`roll_01.wav`, `roll_02.wav`…), so add or delete takes freely. `MoveRecordings.cs` lists them with their levels.
  - Put a stream in `Replace` to override one sound. Clear `Recordings` or delete the folder to go back to simple synthesised sounds.
- **`ImpactFx`** adds dust, a small camera knock and controller rumble to landings, skids and crashes. `Dust` and `Shake` turn them off, and `Knock` shakes for something of your own. Blows have [impact of their own](addons/parkour_classes/README.md#hit-impact).

The pause menu has switches for sounds, grunts, menu clicks, the hall's ambience and the level of the fight music, and for shake and rumble.

## Input forgiveness
A jump pressed up to 0.12 s after running off an edge still counts (`LateJumpTime`), and a jump or slide pressed up to 0.15 s before landing happens on landing (`EarlyPressTime`). This covers every move that starts with the button on the ground. Your controller should do its plain jump when `Step()` returns `Jump`.

## Meeting a wall
Running straight into a wall, the character stops themselves with their hands (`BraceAtWalls`). Sprinting into one is a crash and a ragdoll (`CrashIntoWalls`, `CrashSpeed`), and so is a dash, lunge, roll, slide, flip or round-off without the room for it (`SlideCrashSpeed`, `FlipCrashSpeed`). Hitting it at a slant slides along it. To go up it instead, press jump at any point from the run-up to just after stopping, and keep holding forward.

## Taking cover
With a weapon that shoots or is thrown in hand, standing still at a wall leans on it: a shoulder on it, or the back when looking away from it. At something 0.5 to 1.25 m high the character crouches behind it, and stands up to aim over it. Walking away ends it. Crouch, jump, dash or prone by hand switches it off until you have moved on. The motor knows nothing of weapons: set `CoverReady` and `CoverAiming` every physics frame, as `demo/DemoPlayer.cs` does. `AutoCover` turns it off. Events: `CoverTaken`, `CoverLeft`. State: `IsTakingCover`, `IsLowCover`, `CoverNormal`, `CoverPoint`.

## Steps and stairs
Moving into a low block steps onto it, leading foot planted on top. It needs no jump and keeps your speed, stairs included. Height is `StepUpHeight` in the agility table; `AutoStepUp` turns it off. `StepFeet` places the foot.

## Lunge and rolls
Holding the dash past its end becomes a low lunge (`LungeSpeed`, `LungeBaseDuration`). Still held, it goes into a roll; with slide held, a lunge or any roll ends prone. Rolls follow the way the body falls. Set `FaceView` while your character faces the view (aiming, first person), so backing off an edge gives a back roll.

## Loose legs
`LooseLegs` lets the legs swing from ledges and bars: they carry on after a catch, trail a shimmy and bump the wall. `Stiffness` and `Damping` tune it. On a ledge they hang firm and only swing a little to balance the body (`LedgeStiffness`, `LedgeDamping`, `LedgeMaxBend`), until both feet go up against the wall, a moment after the catch, and step along it in turn as they shimmy (`FeetOnWall`). Where there is no wall under the ledge they stay loose. Add it under the skeleton after any leg IK.

## Motion smoothing
The motor moves the body exactly where each move needs it. Two things keep that from looking mechanical:

- **`MotionSmoother`** carries the old motion on for a moment where one move joins the next, and fills in the frames between physics ticks on fast screens. It only gives an `Offset` for the model and camera (at most about 0.35 m, gone within half a second); the collision body is untouched. Add it to `Visual`'s position as in `demo/SoldierAnimator.cs`, and set `Smoother` on `ParkourCamera`.
- **Contact placement** bends each clip to the obstacle: hands on the real edge in mantles, ledges and vaults, and the leading foot on the real block in steps.

Holding forward through a mantle or ledge climb comes out of it already moving (`ClimbExitSpeed`).

## Precision jumps and beams
Jump toward a small top (posts, rails, beam ends) and the jump is aimed to land on it and stick. On anything up to 0.45 m wide the character balances. Moving along it the lean grows by itself, faster at low ratings, and they come off unless you steer against it. Standing still they steady themselves. Hold sideways to step off. Events: `PrecisionJumped`, `PrecisionLanded`, `BalanceStarted`, `BalanceEnded`, `BalanceLost`. State: `IsBalancing`, `Lean`.

## Crouching, crawling and prone
The slide action crouches when standing or moving slowly, and again to stand. A crouched character goes down to a crawl by themselves under gaps lower than 1.05 m, down to 0.7 m, and stays low until there is headroom. The prone action, or holding slide, lies down; slide rises to a crouch and jump stands up, pushing up with the hands (`RiseTime`, `Rising`, `IsRising`). A slide ends prone, and so does a ragdoll.

Dash while prone rolls onto the back and over again (`IsSupine`, `RolledOver`). Feet toward the view, the character can aim, shoot, throw and push along from there.

## Bars and poles
Jump at a thin horizontal bar to swing on it. Hold forward to build the swing, jump to let go, slide to drop. On a thin upright pole, forward and back climb, left and right go round it, slide slides down and jump leaps off. Both are recognized from thin cylinder, capsule or box collision shapes. State: `IsOnBar`, `SwingAngle`, `IsOnPole`.

Jump at a pipe while moving along it to hang from it: forward and back move hand over hand, jump climbs on top (or leaps off while moving) and slide drops. On top you balance, and slide swings back under.

**Zip lines:** add a `ZipLine` node and set `End`. Jump at the cable to take hold of it, still. Push along it to climb hand over hand, up or down: 5 m up a 45° line takes a normal character's whole stamina (`LineClimb`), and out of breath they can only hang on or go down. Slide lets it run to the lower end, slide again lets go, and jump leaps off. `tests/lines_test.tscn` covers it.

## Momentum
**Slide-hop:** jumping out of a slide keeps its speed, and sliding again as you land adds 6% each time, up to `SlideHopMaxSpeed` (11.5 m/s). Each further wall-run in one airtime adds 8%, up to `WallRunMaxSpeed`; those are magic.

Chaining moves builds `Momentum` (0–1), worth up to 12% more speed. Stopping or falling loses it. `ScaleGroundSpeed` already includes it; set `MomentumBonus` to 0 to turn it off.


# Controllable ragdoll
When a fall goes beyond saving, physics takes over and you steer the body until it lands. It starts when falling faster than about 12.5 m/s (an 8 m drop) at rating 8, a little later at higher ratings and sooner at lower ones; when you hit the ground upside down in a flip; when you mistime a flip landing; when a move beyond your ability fails; when your grip gives out; or while you hold the `ragdoll` action. Letting go of the button recovers: in the air, on your feet, or by rolling out of a tumble. A fall that is already too fast can't be saved.

| Hold | Body |
|---|---|
| Slide | Tuck: arms and legs pulled in. Smaller, spins faster, and braced for the hit |
| Jump | Spread out: spins slower |
| Left / right | Reach out with that arm and leg |
| Forward / back | Legs out in front / arms overhead |
| Slide + direction | Stay tucked and put out only that limb |

The muscles only push limbs against each other, so the change in spin comes from the physics. You can shape a spin but not create one. A hard hit makes the body go limp for a moment. Joints stop where a person's do, so knees and elbows never bend backward. Once it lies still, a body on its back rolls onto its front, lies prone a moment (`ProneRest`) and gets up from there. Holding slide or prone stays down.

The limb buttons reach one hand or leg toward where the camera looks, and a hand closes on whatever it touches: a ledge, a pole, a person. Slide then pulls toward it. `LimbControl` and `CanGrab` turn these off; set `View` to the camera's basis each frame.

Add a `ParkourRagdoll` under the `Skeleton3D` of a Mixamo-style humanoid that faces +Z and set its `Motor`, as in `demo/SoldierAnimator.cs`. Without one, falls work as before. `StartRagdoll(spin)` starts it from code, for example when hit by a car. Its `Impact` event gives the body part and the speed lost, for sound or damage. Tune with `RagdollFallSpeed` and `RagdollFallSpeedPerRating` on the motor.

## Round-off and backflip chain
Flip while running does a round-off that lands facing backwards. Press flip again as you land and it turns into a backflip, and each backflip you time right leads to the next.

- A press counts from 0.2 s before touchdown to 0.1 s after. The early part shrinks along the chain, down to 0.1 s.
- Pressing too early ends in a ragdoll (`BotchedFlipRagdolls` off: a stumble). Not pressing just lands.
- The hint is a thin ring on the ground that closes in: red while a press would be too early, white when it counts, plus a light tap on the gamepad. It comes from the `FlipCue` node: leave the node out for no hint, or build your own from `LandingCue`, `IsLandingWindow` and `LandingPoint`.

Change the timing with `LandingWindow` and `LandingGrace`.


## Gymnastics
`ParkourMotor.Gymnastics.cs` and `.Tricks.cs` hold the moves that go over the hands, and the shapes a flip can take. The palms stay where they touch the ground, on slopes and steps too, and a run carries through.

- **Sideways:** `SideMove` picks what flip and left or right does. `Auto` takes the hardest one the agility is up to: cartwheel, one-handed cartwheel from 10, side aerial from 14. One-handed leaves the hand with the weapon free.
- **Handstand:** steer and the hands walk, on the ground or along a rail. It tires, and off an edge it goes over onto the feet.
- **Flip shapes:** holding flip goes straight (`IsLayout`), and a sideways push as it rises adds a full twist (`FlipTwist`).
- **Bars:** `GiantSwings` and `ReleaseMoves` switch those off. A release move only starts with a second bar level with this one, up to `ReleaseReach` away.
- **Injuries:** `HurtArms`, `HurtLegs` and `BadHand` say what is broken. One bad arm rules out everything on two hands, but a cartwheel on the good one still goes. One bad leg rules out the webster, and two any flip or cartwheel, but not a handstand.
- **From code:** `TryCartwheel`, `TryHandspring`, `TryKipUp`, `TryHandstand` and `TryFlip` start one, for a class or an enemy.

## Wall flips
- **Facing a wall**, standing or in the air, flip does a backflip off it.
- **During a wall-run**, flip does a side aerial away from the wall and carries up to 4.5 m/s of the run's speed along it. If another wall is within reach, holding forward lands you running on it (if you have a wall-run left).
- **In the air beside a wall**, flip does a side aerial straight away from it.

Side aerials go straight-legged or tucked. The pause menu sets which, and slide held as it starts does the other.

In the air, the first and last count as wall kicks: they share that limit and need a different wall each time. Tune them with `WallFlipUp` and `WallFlipOut`.

## Clumsiness
From rating 7 down to 1, a character drifts off course, stumbles, falls over, makes weak jumps and fumbles mantles. Landing hard knocks them down: from about 2 m at rating 1. Set `ClumsyMovement` to false to turn it off. In your controller, pass the input direction through `Stagger()` and multiply jump speed by `JumpScale()`. Call `FallOver()` yourself for hits and explosions.

## Magic
**Off by default.** Turn it on with **Magic moves** in the pause menu, or `AllowMagic`. While it is off, each move stops at the human limit, so the table's higher counts of wall kicks, air dashes and wall-runs only apply with it on.

Moves no human could do are treated as magic and show it: the second and third air dash in one airtime (the first dash is an ordinary burst), the third wall kick in one airtime, a wall-run past 1 second or a second one in a row, and ledge jumps over 1.9 m. Add a `MagicVfx` node for the built-in sparks, ring and light (colors are exported), or use the `MagicBurst` event and `IsMagicActive` for your own. The limits are under Magic on the motor. Set `AllowMagic` to false to keep every move to what a person could do.

## Wall kicks
A kick bounces the view direction off the wall, up to `WallKickMaxAngle` (50°) from straight out. For `WallKickLockTime` the body moves only that way and turns to face it, and dashing is off. The same wall can't be kicked twice in one airtime, and each further kick is lower (`WallKickFade`). Kicks still count shortly after leaving the wall (`WallContactGrace`).

While `IsWallJumping` is true, ignore look input in your controller, as `demo/DemoPlayer.cs` does. Set `TurnBodyOnWallKick` to false if your body's yaw isn't the view.

## Camera
`ParkourCamera` goes on a pivot node under the body, with a `SpringArm3D` child holding the `Camera3D`. Set `View` or call `Cycle()` to morph between views. It drops low during slides and rolls and pulls in beside walls. In first person `HeadBob` (0–1, default 0.25) sets how much of the body's bobbing reaches the eyes; set `Steady` while a weapon is up to take it out altogether, and pass `Inside` on to `ParkourWeapons.FirstPerson` so the weapon is held to the view. First person hides only the head and rides on the upper body, so you see your own body (`ShowBodyInFirstPerson`, `FirstPersonTilt`). Sprinting widens the view with a slight fisheye (`SpeedEffects`, `SprintFov`, `SprintLens`). While aiming, the view wanders a little (`AimSway`, `SwayDegrees`): about 1.3° at rating 1, 0.5° at 8 and 0.1° at 20, more when tired or moving, less when crouched or prone. Your controller yaws the body and passes pitch to `AddPitch()`.

## Screenshots and clips
`addons/capture_tool/` is a separate, reusable addon adapted from the Photo and Record buttons in [Module-Language-Learning](https://github.com/Greiye/Module-Language-Learning). Add a `CaptureTool` node to any scene.

- **P** saves a full-size PNG. **V** starts and stops a clip (30 fps, up to 1280 px wide and 2 minutes; change these on the node).
- Files go to `Pictures/<project name>/`, named by game state, such as `parkour-agility15-wall-run-2026-12-22-19-45-10-123.png`. Set `CaptureTool.Tag` to describe your own game's state.
- Clips are `.avi`, or `.mp4` if [ffmpeg](https://ffmpeg.org) is installed. They have no sound.
- The three are input actions made at the start (`capture_photo`, `capture_record`, `capture_hide`), so they can be rebound like any other.
- **H** hides the on-screen text and buttons for clean footage. The window title still shows REC.

## Debug mode and normal play
The demo starts in **debug mode**: every stat but agility at 20, health and stamina always full, and arrows, bullets, knives and health kits that never run out. DEBUG in the top right corner says so. Turn it off under Practice in the pause menu for the class's own stats and finite weapons: 12 rounds and three more magazines, twelve arrows of each sort, and what is thrown has to be picked up. Starting over refills them. `GameMode.Debug` is the switch; the tests start with it off.

The health and stamina bars are always there. `GameMode.InCity = true` hides them, for a place with no fighting; nothing sets it yet.

**Health kits** (`addons/parkour_classes/HealthKits.cs`): one to start with, three at most, more on the floor of the arena and the sword yard. A kit takes 2.5 s at half pace and heals 40 as it goes. Being hit, dodging, attacking or jumping stops it, and what is left of it is kept. Without one, health only comes back to a third. With `Delve` on, a kit only stops bleeding and splints. `res://tests/game_mode_test.tscn` covers all of it.

## Reading your body, and the stat yard
Stamina and grip are diegetic by default: breathing turns audible from 0.30 exertion and deepens as you tire, posture slumps while moving when worn out (hands on knees when still), and a failing grip shakes the hands from 0.6 grip, slips and re-grips below 0.25, creaks, and trembles the gamepad. The stamina bar, grip ring and move-name flashes are training/debug aids behind **Meters on screen** in Camera and screen (off by default). Host games keep the old behavior: `StaminaMeter.Enabled`/`GripMeter.Enabled` default on in the addon; the demo turns them off.

South of the hall is the **stat yard**: a stat dial (all seven stats, yard-only sandbox — leaving restores your character), Boulder Row (lift/carry/push/throw, weights 0.5–5, signs carved with the Strength each needs), the Library (graded books; Intellect decides how much of the page you can read, Wisdom whether you see what it means), and the Long Hold (hang bar plus a depth dial that caps stamina, as deeper dungeon floors will). Attack interacts, aim + attack is the second verb (dial down, put down/push, close book). Charisma/Willpower/Agility stations and the two-person boulder lift come later; the weight-4 boulder is sized for it.

## Automated test
```
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
```
Drives the demo player through mantle, dash, slide, wall run, wall kick, ledges, flips, backflip chains, vaults, free-running, wallspin, wall climb at any timing, stopping at and crashing into walls, skids, turning on the spot, starts and landings, feet on slopes, late and early presses, steady aiming, stamina, looking round, footsteps, the climbing-only starter, precision jumps, balance, crouch and crawl, bars, poles, momentum, the ragdoll, clumsiness, magic, attempts, grip, weapons, steps, round and sloped obstacles, motion smoothing, rolls by direction of fall, lunges, loose legs, one-handed shooting, moving targets, cat leaps, tic-tacs, zip lines, pipes, corner swings, tight gaps, vault styles, dropping to hang, slide-hops, move sets, the random course, slow motion, the pause menu, test stations, roll, sprint, gamepad input, camera views and speed at several ratings, checks that the matching animations play, and prints PASS/FAIL. It exits with code 1 on any failure. Add `-- --part=1` to `6` to run one part; the six can run at the same time. `res://tests/class_test.tscn` tests the classes the same way, `res://tests/all_classes_test.tscn` tests the newer ones (`-- --class=Bard` for one), `res://tests/gymnastics_test.tscn` tests cartwheels, handsprings, handstands, giant swings and the shapes of flips (parts 1 to 3), `res://tests/music_test.tscn` tests the Bard's music and its tuning, `res://tests/sword_test.tscn` tests the sword, `res://tests/wall_grab_test.tscn` measures how long the hands take to catch a ledge (parts 1 to 3), `res://tests/no_enemy_test.tscn` presses every button of every class with nobody there and expects a move or a reason (`-- --class=` works there too), `res://tests/grappling_test.tscn` tests the Grappler's grabs, moves, ground positions, escape time, stats, yanks, walls, drops and shields (parts 1 to 6), `res://tests/jiu_jitsu_test.tscn` tests each lock and choke, limp limbs, crawling and their settings (parts 1 to 4), `res://tests/building_test.tscn` tests the building loader and drives the player through the building yard, `res://tests/enemy_test.tscn` tests the enemies that fight back (parts 1 to 5), `res://tests/agent_ai_test.tscn` tests that the enemy AI base matches its original, and `res://tests/feel_test.tscn` tests getting hurt, limb control, lying face up, limb climbing, pushing, wrestling and aim sway. `res://tests/familiarity_test.tscn` tests the rules of weapon familiarity and `res://tests/familiarity_play_test.tscn` tests them in play. `res://tests/diegetic_test.tscn` tests the meters-off defaults, breathing/grip channels and flash gating, `res://tests/test_yard_test.tscn` tests boulder/book/depth/dial rules, `res://tests/menu_test.tscn` starts every module from the menu and comes back, then binds a knife, fights with it and takes the worn knife back to the bench. `res://tests/crafting_core_test.tscn` and `res://tests/crafting_bench_test.tscn` test weapon crafting by itself, and `res://tests/stretch_test.tscn` and `res://tests/stretch_bench_test.tscn` test lengths, bows, arrows and old saves. The other tests run without it.

## Performance profile
```
godot --headless --fixed-fps 60 --path . res://tests/perf_test.tscn
```
Times where frame time goes: an empty scene, the idle player, a scripted parkour run, 8 fighting enemies, 4 allies with 4 enemies, a tavern campaign wave, the weapon-crafting core, and building parse/load. Each scenario warms up, then prints one `PERF` line with average/p95/max wall-clock ms per frame, managed allocation per frame, GC collections, and node/object counts. `-- --frames=1200` times more frames; `-- --only=enemies,crafting` runs a subset. Headless measures no rendering, and `--fixed-fps` makes delta artificial, so compare scenarios and branches on the same machine rather than trusting the absolute ms.

## CI, perf budgets, and the Windows build
`.github/workflows/ci.yml` runs on every pull request and push to `main`: `dotnet build`, the module boundary check (`tools/check_boundaries.py`, once present), every headless test suite as its own matrix job, and the perf harness checked against `tests/perf_budgets.json` by `tools/check_perf_budgets.py`. Budgets gate allocation and median ms (ratified from the 2026-12-25 profiling run, ~3x median headroom); avg/p95 are report-only because they swing wildly under CPU contention. Budgets are regression ceilings — ratchet them down after allocation work, never up to make CI pass. On pushes to `main` (and manual dispatch) CI also exports the Windows build and uploads it as the `ParkourMovement-windows` artifact.

To export by hand: install the Godot 4.8 mono export templates (Editor → Manage Export Templates), then
```
godot --headless --path . --export-release "Windows Desktop" build/windows/ParkourMovement.exe
```
The preset (`export_presets.cfg`) is x86_64 with the PCK embedded, so testers get one `.exe` (plus the .NET runtime files Godot puts beside it — zip the whole `build/windows` folder). `*.json` is in the include filter so `.building.json` files ship. The version shown in the start menu Credits comes from `application/config/version` in `project.godot`; bump it and the preset's file/product version together per release.

## Performance profile
```
godot --headless --fixed-fps 60 --path . res://tests/perf_test.tscn
```
Times where frame time goes: an empty scene, the idle player, a scripted parkour run, 8 fighting enemies, 4 allies with 4 enemies, a tavern campaign wave, the weapon-crafting core, and building parse/load. Each scenario warms up, then prints one `PERF` line with average/p95/max wall-clock ms per frame, managed allocation per frame, GC collections, and node/object counts. `-- --frames=1200` times more frames; `-- --only=enemies,crafting` runs a subset. Headless measures no rendering, and `--fixed-fps` makes delta artificial, so compare scenarios and branches on the same machine rather than trusting the absolute ms.

## Install
Copy `addons/parkour_movement/` (and `addons/parkour_weapons/` if wanted) into your Godot C# project, or add this repo as a git submodule at that path. The `.csproj` in this repo exists only to build-check the module.

Add input actions `jump`, `dash`, `slide` and `flip`, and optionally `limb_left_hand`, `limb_right_hand`, `limb_left_leg`, `limb_right_leg` (bound for you if missing), `freerun`, `ragdoll`, `prone`, `slowmo`, `attack`, `aim`, `pistol`, `knife`, `hammer` and `weapon_next`. The names can be changed on the motor.

## Use
1. Add a `ParkourMotor` node as a child of your `CharacterBody3D`. Set `Body` and `Collider` (the body's capsule, lowered while sliding), and assign a `ParkourAgility` resource with a `Rating`.
2. In your controller's `_PhysicsProcess`, after computing velocity and before `MoveAndSlide()`:

```csharp
using ParkourMovement;

[Export] ParkourMotor _parkour;
[Export] float _baseRunSpeed = 5.5f;

public override void _PhysicsProcess(double delta)
{
    float speed = Input.IsActionPressed("sprint")
        ? _parkour.ScaleSprintSpeed(_baseRunSpeed)
        : _parkour.ScaleGroundSpeed(_baseRunSpeed);
    Vector3 wishDir = _parkour.Stagger(/* your camera-relative input direction */);
    Vector3 velocity = /* your normal movement + gravity */;

    var step = _parkour.Step(delta, velocity, wishDir);
    if (step.TookOver)           // mantling, vaulting or on a ledge: the motor moves the body
        return;

    velocity = step.Velocity;
    if (step.Jump)
        velocity.Y = jumpVelocity * _parkour.JumpScale();

    Velocity = velocity;
    MoveAndSlide();
}
```

Call `CancelAll()` after teleporting or respawning the body.

Hook animation, sound or camera shake to the events `Dashed`, `Lunged`, `LungeEnded`, `WallKicked`, `MantleStarted`, `MantleEnded`, `SlideStarted`, `SlideEnded`, `WallRunStarted`, `WallRunEnded`, `Rolled`, `RollEnded`, `LedgeGrabbed`, `LedgeJumped`, `LedgeClimbStarted`, `LedgeClimbEnded`, `LedgeReleased`, `LedgeSlipped`, `FlipStarted`, `FlipEnded`, `FlipTimed`, `FlipBotched`, `VaultStarted`, `VaultEnded`, `WallClimbStarted`, `WallClimbEnded`, `Stumbled`, `Fell`, `GettingUp`, `GotUp`, `JumpBotched`, `CrouchStarted`, `CrouchEnded`, `BarGrabbed`, `BarReleased`, `PoleGrabbed`, `PoleReleased`, `RagdollStarted`, `RagdollEnded`, `RagdollRecovered`, `ProneStarted`, `MoveFailed`, `Winded`, `CaughtBreath`, `PushedOff`, `Landed`, `Skidded`, `Braced`, `Crashed`, `CatLeaped`, `TicTacked`, `CornerSwung`, `SqueezeStarted`, `SqueezeEnded`, `ZipStarted`, `ZipEnded`, `PipeGrabbed`, `PipeReleased`, `LedgeLowered`, `SlideHopped`, `SteppedUp`, `RolledOver`, `Hurt`, `LimbClimbStarted`, `LimbClimbEnded`, `LimbPlaced` and `MagicBurst`. `IsSliding`, `IsRolling`, `IsWallJumping`, `IsWallRunning`, `WallNormal`, `IsFlipping`, `Flip` and `IsWallFlip` give the current state.

Assumptions: the body's origin is at its feet, and `WorldMask` covers the climbable geometry.

## Status
The headless smoke test passes in Godot 4.8 with .NET 10. It needs Godot 4.4 or later. The feel has not been tuned by hand yet, and no physical gamepad has been tested.
