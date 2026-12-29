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

Limited sight (`Chapter1Sight.cs`): from Floor 2 down the world goes black past the torch, 18 m full and 6 m burnt
out, counted from the character. Depth fog on a copy of the map's environment, no extra pass; the camera's far plane
comes in to 80 m. Brazier embers and the flare ignore the fog. Floor 1 is sunlit and unlimited; the ascent widens
back to daylight. Live switch and range on the Systems screen. Enemies' own senses are unchanged.
Pictures: tests/sight_capture.tscn.
