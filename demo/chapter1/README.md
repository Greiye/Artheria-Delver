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
Look: the air (fog, ambient) sits on the camera while in the caves and the map's sun is off; `LeaveCave` puts both back.
Lights: at most one shadowed daylight shaft per open area, everything else shadowless; the torch and brazier pool are unchanged.
These caves use smooth, realistic textures, not the 32 texel Delta atlas, to match the reference pictures.
Stills: `res://tests/cave_shots.tscn -- out=/tmp/shots` (add `walk=2` with `--write-movie` for a clip).

Limited sight (`Chapter1Sight.cs`): from Floor 2 down the world goes black past the torch, 18 m full and 6 m burnt
out, counted from the character. Depth fog on a copy of the map's environment and on the caves' own air, no extra pass; the camera's far plane
comes in to 80 m. Brazier embers and the flare ignore the fog. Floor 1 is sunlit and unlimited; the ascent widens
back to daylight. Live switch and range on the Systems screen. Enemies' own senses are unchanged.
Pictures: tests/sight_capture.tscn.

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
