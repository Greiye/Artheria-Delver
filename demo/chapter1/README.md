# Chapter 1: The Delve (vertical slice, 2026-12-26)

Entry: start menu -> "Chapter 1: The Delve" (class = arena picker, all classes).
Flow: existing TavernCampaign fight -> haggle prompt -> Floor 1 ruin (artifact,
slow-time unlock) -> trap drop Floor 2 (monsters/traps, cap 0.60, golem climb +
core-drain E) -> gold room (glow tell) -> Floor 3 collapse ascent -> recap.

Stubs, honestly: haggle is a button prompt (dialogue system is a parallel track);
monster combat uses existing ClassEnemy foes beside the monster GLBs; golem
core-drain is proximity+E; artifact hum audio not wired; layouts greybox+props.
Props: BuildingModule Chapter 1 kits; monster licenses in props/MONSTER-CREDITS.md
(Quaternius CC0), procedural kits have no third-party license.
Test: tests/chapter1_test.tscn (rules + full flow).

## Systems batch (2026-12-26)
VN bandit portrait: Reference-Artstyle art, chroma-keyed alpha, breathing idle authored as
`portraits/bandit-smirk.webm` (VP8 alpha). This Godot 4.8 build has no WebM loader
("No loader found"), so in-engine playback uses animated alpha-PNG frames
`portraits/bandit-idle-0..7.png` (same loop); VideoStreamPlayer path activates if a
WebM-capable build loads the stream. Expressions beyond smirk not yet generated.
Torch: 1 pooled shadowless OmniLight + brazier pool capped 4 nearest (distance-culled),
emissive/label glow fakes, flicker = energy noise, 120 s burn, relight at braziers.

## Temple caves (2026-12-29)
`Chapter1.Caves.cs` lays out the three floors, `CaveKit.cs` has the pieces (worn blocks, rock sheets, roots,
water, light shafts), `cave/` the CC0 textures, models and shaders. Rule positions (artifact, traps, pickups,
golem ledges, gold opening) did not move. Each floor is merged per material (12 to 260 draw calls a view).
The paving (`StoneFloor.cs`) breaks flagstone by flagstone, as hard as a stone block of a building. Solid rock lies a metre
under it, so a hole can always be climbed out of. Every respawn makes the floors whole. Stepping pillars, shelf, bridge and
the carved disc do not break. `StoneFloor.Broke` and `Mended` are for whatever stands on them (`Chapter1.Floors.cs`).
Look: the air (fog, ambient) sits on the camera while in the caves and the map's sun is off; `LeaveCave` puts both back.
Lights: at most one shadowed daylight shaft per open area, everything else shadowless; the torch and brazier pool are unchanged.
These caves use smooth, realistic textures, not the 32 texel Delta atlas, to match the reference pictures.
Stills: `res://tests/cave_shots.tscn -- out=/tmp/shots` (add `walk=2` with `--write-movie` for a clip).

Limited sight (`Chapter1Sight.cs`): from Floor 2 down the world goes black past the torch, 18 m full and 6 m burnt
out, counted from the character. Depth fog on a copy of the map's environment and on the caves' own air, no extra pass; the camera's far plane
comes in to 80 m. Brazier embers and the flare ignore the fog. Floor 1 is sunlit and unlimited; the ascent widens
back to daylight. Live switch and range on the Systems screen. Enemies' own senses are unchanged.
Pictures: tests/sight_capture.tscn.

Traps (`Chapter1.Traps.cs`): Architect's machine parts, laid out in code with `MachineTable`; only the floor one is on runs.
Floor 1: a dart plate at the landing. Floor 2: two blades and a run of spikes on the safe way, a dart wall on the right of the gallery;
the quick way over the blocks is clear. Floor 3: flame jets, two presses and a step of spikes, each with a gap or a moment to pass.
A hit takes stamina first and blood only when that is gone (`Chapter1Rules.TrapHit`). Enemies take the full harm, the companion and allies none.
A plate or spikes go down with their flagstone when it breaks, and are back when the floor is mended.
Test: `tests/chapter_traps_test.tscn`.

## Project Delve intro (2026-12-29, rough version in plain blocks)
Entry: start menu -> "Project Delve: from the start" (`Chapter1.Open(player, 5)`). The old Chapter 1 entry still starts at its tavern.
Flow (`DelveIntro.cs`, `Beat`): night market, no class -> stall, five weapons, buying one sets the class -> ask at the bar ->
first wave, the last one runs for help -> second wave -> the Dealbreaker's entrance (any confirm button skips it) -> fight in the yard ->
the Dealmaker's offer -> Chapter 1's haggle -> fade -> temple climb with limb climbing on -> `StartDungeon()`.
Knocked out: the fight starts over. A fall in the climb: back to the last ledge, nothing lost.
Posts: his overhead smash breaks a post it comes down on and staggers him 2.6 s. That is the opening to finish him.
The loan pays off in the climb on the interact button: the rope at the second wall, the grapple at the bridge.
`Townsfolk.cs`: walkers and bystanders, the soldier model without a fighting mind. Talk: `dialogue/act1/delve_intro.dialogue`.
Stand-ins: the longsword is the Fighter's blade with a sword's shape and the same reach; the spear is the staff with a point and has no
thrust; the axe is a hatchet the Brawler swings as a prop; the Dealbreaker is a large Staff Fighter with a hammer head on the staff.
Tests: `tests/delve_intro_test.tscn` (`-- --class=Rogue` for one class). Stills: `tests/delve_shots.tscn -- out=/tmp/delve`.

## Set route, companion, dog and the one that climbs (2026-12-29)
Nothing here is random: every area, hold and enemy is placed by hand. The temple climb and Floor 2 are built this way so far, in plain blocks.
Floor 2 (`Chapter1.Belly.cs`): broken causeway -> scythe gallery -> the leap -> gate -> guardian. Amber paint is the quick way, pale paint the safe one.
Vault, slide, vault through the gallery builds the momentum to land the 8.6 m leap on your feet; without it a jump only catches the edge.
The shelf on the left goes round at a walk. Clumsy classes such as the Wizard stumble on the gallery blocks and are better off on the safe way.
A pit puts you back at the last safe spot; an enemy that falls in is gone.
The runner (one red Rogue) drops through the roof behind you in the gallery and follows by climbing and jumping. The gate shuts it out, or stop and fight it.
Temple climb (`DelveIntro.cs`): both walls are laid out by hand (`FirstWall`, `SecondWall`). The ledge before the second wall holds for 1.3 s, then falls; the wall behind it stays climbable.
`CameraShot.Play(...)`: a camera move between marks with the player held still and the readouts hidden. Jump, interact or accept skips it.
`Company.cs`: the companion (a Ranger as a stand-in; who they are is not decided, lines are text only) and the dog (`Pet.cs`: follows, points at pickups, shows the way when you dawdle).
`addons/parkour_classes/enemies/Route.cs`: stops and the moves between them (walk, jump, climb, burrow), and `RouteRunner`, which carries a body over them. Give a `ClassEnemy` a `Runner` and it can follow you anywhere the route goes; without one it stays on foot.
Tests: `tests/level_test.tscn` (`-- --part=1..6`). Stills: `tests/level_shots.tscn -- out=/tmp/level only=leap`, clip: `film=belly` or `film=climb` with `--write-movie`.
