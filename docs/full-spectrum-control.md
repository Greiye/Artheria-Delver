# Full-Spectrum Control — spec (Artheria: Delver)

LLM-readable implementation spec. Reference implementation:
`addons/parkour_classes/CombatControls.cs` (`Gesture`, `CombatControls`,
`SlideQteRules`), host wiring `demo/DemoPlayer.CombatControls.cs`.
If this doc and code disagree, code wins; update doc in same PR.

## 1. Principle
One grammar for every weapon and fighting style. Right stick gesture =
strike family; gesture speed = power; stick end height = target height;
weapon/style = stats (reach, windup, recover, damage, clip) only.
Controller-first; keyboard/mouse fallback maps to same actions
(mouse flick vector replaces stick path, keys replace buttons).

## 2. Input sampling
- Sample right stick every physics frame (60 Hz) while: R2 (`attack`)
  held with weapon out, OR boxing/taekwondo stance active.
- Stick coordinates: x right, y down (Godot), range -1..1, up = -Y.
- Deadzone 0.25: samples inside are rest. Gesture starts when stick
  leaves deadzone, ends on return inside deadzone OR 0.45 s timeout
  (`Gesture.MaxGestureTime`), whichever first. Buffer max 27 samples.
- Flick threshold: end magnitude >= 0.65 (`FlickThreshold`) or path
  travel >= 0.65. Below that: no strike (aim/steer only).
- Cooldown: one gesture per strike; new gesture only after stick
  returns inside deadzone (prevents double-fire from one flick).

## 3. Gesture grammar
Features from path: displacement d = end-start, travel = sum segment
lengths, turn = sum signed angle between consecutive segments (rad),
power = clamp(travel / seconds / 6, 0.3, 1.6), height =
clamp(0.5 - end.y*0.5, 0, 1) (stick high = strike high).

| Gesture | Detection | Meaning |
|---|---|---|
| FlickUp | \|d.y\|>=\|d.x\|, d.y<0 | overhead / front kick / jab-cross family |
| FlickDown | \|d.y\|>=\|d.x\|, d.y>0 | rising / axe kick / uppercut |
| SweepLeft/Right | horizontal dominant, \|turn\|<=1.1 | side cut / roundhouse / hook |
| ArcLeft/Right | horizontal dominant, \|turn\|>1.1 | curved cut / crescent kick |
| Circle | \|turn\|>4.2 | spinning strike / hook kick |
| HoldRelease | stick held deflected >0.35 s then flick | haymaker / back kick (power strike) |
| None | travel and displacement below threshold | steer/aim only |

## 4. Mapping per style/weapon
Weapons (R2 held + gesture): FlickUp=Overhead, FlickDown=Rising,
Sweep/Arc=side cut that side, Circle=low spin cut, centre tap=Thrust.
Stats (reach m / windup s / recover s / damage): Knife 1.25/.10/.20/14,
Hammer 1.55/.26/.42/26, Sword 1.65/.14/.24/18, Pistol-whip
1.15/.12/.22/10, Fists 1.30/.11/.20/9. Overhead dmg x1.25 windup x1.2;
Rising x1.15; Thrust x0.9 windup x0.8. Damage *= power;
windup /= max(power,0.6). Height>0.66 targets Head, <0.33 leg, else torso.
Sword special: R2 held also steers blade (`Sword.Steering/Steer`);
flick swings from steered side. Camera soft-locks nearest foe in 70
degree cone, 6 m, while R2 held; release returns camera. No hard lock.

Boxing (Fight Night clock + boxer revision 2026-12-26,
`BoxingFullSpectrum.cs` + `BoxerControl.cs`):
- Punches (gesture grammar, `PunchGesture`): quick flick to 11
  o'clock = jab orthodox / cross southpaw; flick to 1 = cross
  orthodox / jab southpaw. Left hook rolls 9-10-11-12, right hook
  3-2-1-12; left uppercut rolls 9-8-7-6-7-8-9, right mirrored.
  Hooks/uppercuts keyed by hand in both stances. Flick: rim >=0.72
  within 0.22 s near 11/1; roll checkpoints within 20 degrees at
  magnitude >=0.55, whole path <=0.75 s; a roll never fires a flick
  punch mid-path, partial/slow paths fire nothing.
- Stance: LB hold 0.25 s toggles orthodox/southpaw (feet-swap step,
  ORTHODOX/SOUTHPAW indicator); jab/cross flicks swap, lead side
  (orthodox left, southpaw right) takes 65% of ambiguous-side hits.
- Guard: LT hold + right-stick clock selects height — 10-to-2 high,
  neutral/side medium, 4-to-8 low. High/medium are held blocks
  covering their height. Low is a timed leg dodge: 0.25 s active
  window on selecting it (evade + counter window), then vulnerable
  until re-selected. LT wins over RB; head height persists.
- Head control: hold RB + right-stick clock. 10-to-2 arc = head low,
  punches automatically become body shots; 4-to-8 arc = head high;
  9/3 = slip left/right. Persists on release; while RB is held the
  stick never punches. No body-modifier button.
- Zones: exactly four — head/lower torso (from head control) x
  anatomical left/right (from punching hand and relative facing).
  No limb targeting, no arm/leg wounds from boxing (guard included).
  The struck side flashes on hit, from front, side or rear.
- Steps: left stick takes discrete grounded steps, 8-way, stance
  facing kept. Plant (12% dwell, root still) -> push-off pulse ->
  swing -> plant; planted foot world-locked, direction fixed at the
  plant. Length 0.35-0.55 m and time 0.32-0.22 s by stick tilt.
  Attacking plants the feet; stepping punches step in. Flick the
  left stick sideways (centre to >=0.85, mostly horizontal) =
  sidestep 0.55 m / 0.26 s. RB never sidesteps.
- Targeting: R3 click toggles lock off (stance kept), click again
  acquires. Stick flicks never retarget; a dead/lost target clears
  the lock with no auto-retarget.
- Clinch: LB tap at <=1.05 m reaches in through the existing torso
  grab (`Hold`, `BodyPart.Torso`, `Hold.Clinching`); LB tap again
  breaks, stick back + tap pushes away 3.4 m/s, punching breaks out,
  and a clinch held 0.9 s breaks itself. Bodies keep 0.80 m
  separation in a live exchange. Clean hits flinch; crippled head
  is a knockdown.
- Enemy boxers run `EnemyBoxing.Decide2` in `EnemyBrain`: step in,
  guard the attacked level, slip, clinch when winded, break clinch,
  counter off guard/parry, cover a crippled head; same grounded steps.
- Real gloves (`BoxerKit.RealGloves`, pause menu, on by default; off =
  the fixed clips above): each fist is a steered limb (`Sword` with
  `GlovePath`, `ClassController.Limbs`), drawn through `GloveArms`.
  Slow stick moves a glove (left half left, right half right); a rolled
  hook or uppercut draws the glove back along that punch's own path and
  the punch carries on from there. It lands where the fist meets the
  body: head, torso, or a glove in its way. Damage, knockback and poise
  scale from 35% (slow or glancing) to 100% (full speed, square on).
  Reach 0.88 m between bodies plus a step of up to 0.55 m.
  Resting gloves stop straights to the head; hooks, uppercuts and body
  shots get round them. LT + stick puts both gloves there; a glove
  moving into a punch (over 1.2 m/s) parries it and opens the counter
  window. A slip takes the real head out of the way.
  An enemy boxer uses them against someone who does, winds up 1.6x
  plus 0.08 s, and reads 60% of punches for its guard.
- Keyboard: WASD steps, double-tap A/D sidestep, Shift+WASD head
  clock (W low, S high, A/D slip), arrows punch the grammar, V power,
  B block/parry, F tap clinch / hold stance, Tab lock toggle, T stance.

Context button, dojo, clip UI, floating text (2026-12-26 evening):
- X (pad) / E (keys), every class: pick up floor items, pull levers,
  press buttons. Nearest target in range + facing cone wins, prompt
  floats over it ("[X] Summon enemy (Boxer)"). No target = the press
  falls through to dash/class action as before; a fired interact
  mutes the class X/B slots and dash for that frame.
- Dojo on the training grounds (mat at the foe arena): SUMMON ENEMY /
  SUMMON ALLY pedestals, one NPC per press, cap 8 alive per side
  (button dims + flashes at cap), spawned as the player's current
  class (Fighter if none), 600 s lifetime with a fade-warning pulse
  in the last 5 s, killed bodies fade out by 2 s after death, leash
  24 m from the mat centre (head back, teleport back past 34 m).
  Lever toggles summoned enemies passive/aggressive. Enemies aggro
  player/allies; allies follow/guard and fight summoned enemies.
- UI modes Full / Minimal-transparent / Hidden (pause menu, Camera
  and screen; opacity slider, default 35%). Minimal = small
  health/stamina bars, mode + stance indicators, prompt and locked
  status only; no debug block, help text or control list. Recording
  or taking a photo auto-applies Minimal and restores the prior mode
  after; recorder chrome hides while recording. Standing rule: clips
  default to minimized, transparent UI.
- Floating text is short/contextual only (prompt, status, name,
  summon count); physical signs carry controls/rules/instructions,
  and the two never repeat each other. Screen-space de-overlap:
  priority prompt > locked status > interactable > NPC name >
  station, cap 6 visible, vertical displacement with leader line/dot,
  distance fade, scale clamp, throttled occlusion fade. Minimal
  keeps prompt + locked status; Hidden hides all floating text.

Taekwondo, locked on, specialized layout (`taekwondo/`, on by default,
`TaekwondoKit.SteeredKicks`): the stick steers a leg instead of drawing.
- Stick past 0.2 raises a knee: left half = left leg, right half = right.
  RT kicks from there; let go and the foot goes down. No lock = camera.
- Within 0.35 of centre = front kick; |x| >= 0.4 = roundhouse; above =
  axe; below = low front kick. Height 0.42-1.64 m by stick y.
- The front kick, the roundhouse and the spinning hook kick follow optical
  captures of a karate athlete (`KickCapture`, `tools/kick_capture.py`,
  CC0): leg, hips and chest. The other kicks are hand-made.
- LB held + RT = turning kick (fixed clips): back / hook / tornado (540
  at a run) / sweep below.
- The leg is a `Sword` with a `SteeredLimb` body: it lands where it
  touches, damage 0.35-1.0 by speed and squareness. Up to 0.8 m slide in.
- Raised shin stops kicks at its height. On one leg: 1 s free, then 50
  balance/s; a blow that lands floors you. Kicking a sword's edge cuts
  the leg for half the sword's damage.
Gestures, with no lock or steering off:
Taekwondo: FlickUp=Front kick, Sweep=Roundhouse, Arc=Crescent,
FlickDown=Axe, Circle=Hook kick, HoldRelease=Back kick. Stats
(reach/windup/recover/damage): Front 1.9/.10/.18/8, Roundhouse
2.1/.18/.28/13, Crescent 2.0/.20/.30/12, Axe 1.9/.24/.34/16,
Back 2.3/.32/.38/20, Hook 2.1/.36/.44/20. Clips: front_kick,
round_kick, spin_back_kick (hand-posed), spin_hook_kick (captured).
Height: >0.66 head (Low=1.3 pass-over), <0.33 low, else middle.

Other styles (karate, capoeira, monk, grappler...): reuse grammar,
map gesture families to that style's existing Strike records; do not
invent new inputs. Grapple throw: LB/F near foe (1.8 m), 12 stamina,
foe floored 1.1 s (no wall slam yet).

## 5. Timing, stamina, cancels
- Root motion: while strike windup, move scale 0.08 (feet plant),
  step-in cap 0.4 m toward facing; recovery move scale 0.15.
  Applies player and enemies. No sliding attacks.
- Dodge cancels recovery (and windup before commit point per
  CombatTempo); dodge does not cancel after strike lands.
- Stamina spent at strike start; insufficient stamina = no strike +
  HUD flash. Weapon swings: sword stamina via SwordWork; other
  weapons free for now (tune after playtest).
- Sidestep: RB dodge sideways for other styles; boxer sidesteps on a
  left-stick flick (RB is head control). Tekken string and counter
  rules above. Launcher/juggle as boxing section.

## 6. Slide QTE
Slide start t=0. Prompt window t in [0.30, 0.75] s: HUD shows
"[Jump] Roll   [Dash] Run". Input A (jump) in window = slide->roll,
keep 90% momentum. Input B (dash) = slide->run, keep 100% + sprint.
Miss (window ends, no input) = slide ends slow, keep 45% momentum.
Early input before window: ignored (no penalty). One QTE per slide.

## 7. Movement-mode radial
Tap mode button (<0.25 s) = cycle Default / Parkour / Free-running (`Motor.NextMode()`).
Hold >=0.25 s = wheel (Default/Parkour/Free-running), right stick picks, release selects.
Tutorial lesson 3 teaches it; lesson 7 checklist shows strike/dodge/push.

## 8. Numbers status
All numbers first guesses for playtest. Tune in CombatControls.cs
constants only; keep this doc in sync.

## 9. QTE parkour set
One grammar: trigger event starts timer, window [start,end] s, perfect =
middle 40% of window, HUD prompt shows input. Momentum multiplier:
Perfect x1.25, Good x1.05, Miss x0.6 (where momentum applies).
| QTE | Trigger | Window | Input | Success | Miss |
|---|---|---|---|---|---|
| Slide | slide start | .30-.75 | Jump / Dash | roll keep 90% / run keep 100% | keep 45% |
| WallRunBoost | wall-run start | .55-.95 | Jump | boost off wall, vy>=3.5 | normal end |
| LedgeMantle | ledge grab | .10-.55 | Jump | fast mantle + momentum | normal climb |
| LedgeDrop | ledge grab | .10-.55 | Slide | drop catch below | normal drop |
| FallRoll | falling vy<-6 | .05-.45 | Slide | roll save, momentum kept | hard landing |
| VaultThrow | vault near foe | .15-.60 | Grapple (LB/F) | foe thrown/disarm, floored 1.0 s | vault only |
| GrappleRelease | rope/grapple swing | .40-.85 | Jump | release boost x momentum | normal release |
| SlideRiseStrike | slide window | .30-.75 | Attack | rising strike from slide | slide ends |
| GolemCoreRip | on core ledge, phase 2 | .20-.70 | E | rip: double core drain | normal drain |
| Catch | ally/item falling near | .10-.50 | Attack | catch (BACKLOG: stub, no ally throw yet) | it falls |
Early input: ignored, no penalty, QTE stays live until window end.

## 10. Per-style gestures
Luchador: Circle=spin throw, FlickDown=slam, FlickUp=suplex lift,
Sweep=arm drag. Staff: FlickUp=thrust, Circle=spin guard, Sweep=sweep,
FlickDown=ground slam. Bow (Ranger): HoldRelease=full draw release
(power = hold time + flick speed), FlickUp=quick shot. Magic
(Sorcerer/Wizard): rune draw — Circle=ring, Arc=arc rune, FlickUp=bolt;
SPEC + STUB only, no rune system yet, mapping table in StyleGestures.
Taekwondo/Boxer/weapons: section 4. All styles share sampling,
deadzone, power, height, root-motion and cancel rules.

## 11. Naming
System: **Full-Spectrum Control**. Sword: **Spectrum Blade** (UI/docs
text; code identifiers unchanged).
