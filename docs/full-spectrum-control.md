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

Boxing (Fight Night): flick up-left=Jab, up-right=Cross, horizontal
sweep=Hook, flick down=Uppercut, hold RB lean >0.35 s + flick=Haymaker.
Frame data (windup/recover/damage/stamina): Jab .09/.17/6/4,
Cross .13/.25/12/7, Hook .16/.28/14/9, Uppercut .18/.32/15/10,
Haymaker .38/.45/24/16. RB + left stick = head lean (clamp 0.45),
parry window 0.18 s. Uppercut/Haymaker launch (foe floored 0.9 s,
juggle keeps floored >=0.45 s per hit). Counter-hit (foe mid windup)
damage x1.5. String 1-2-3 within 0.9 s: damage x1.0/x1.1/x1.3.

Taekwondo: FlickUp=Front kick, Sweep=Roundhouse, Arc=Crescent,
FlickDown=Axe, Circle=Hook kick, HoldRelease=Back kick. Stats
(reach/windup/recover/damage): Front 1.9/.10/.18/8, Roundhouse
2.1/.18/.28/13, Crescent 2.0/.20/.30/12, Axe 1.9/.24/.34/16,
Back 2.3/.32/.38/20, Hook 2.1/.36/.44/20. Clips: front_kick,
round_kick, spin_back_kick, spin_hook_kick (CMU retarget set).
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
- Sidestep: RB dodge sideways (existing Avoid), Tekken string and
  counter rules above. Launcher/juggle as boxing section.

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
