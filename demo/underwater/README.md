# Temple of Olivian Gouarhendt (the sunken temple)

Start menu > Works In Progress > Temple of Olivian Gouarhendt. A test area for `addons/swimming`, built by hand in `SunkenTemple.cs` with the caves' `CaveKit`. Not part of the campaign.

1. **Pool**: safe, learn to dive and rise. Talk to the guide.
2. **Tunnel**: no air but one pocket halfway, whose surface is lower than the water outside.
3. **Hall**: mermaids, fish, the shrine. Air above.
4. **Run**: a current of 1.2 m/s and the shark. It does 3.8 m/s in the water: more than a stroke (2.2), and it needs a start to catch a hard kick (3.5).
5. **Shaft**: up and out over the edge.

- `../DemoPlayer.Swim.cs`: the player's swimming, for every class, in any water. At the surface with jump held the motor takes over, so climbing out is the usual ledge or mantle.
- `../WaterWatch.cs`: sets `Wading`, `Swims` and `Submerged` on every `Combatant` from `Waters`. Pools (`LiquidHarm`) and the river (`OpenWorld`) are sources like this place's boxes.
- Under water: thrusts count full, slashes, punches and kicks half (`CombatRules.UnderWater`), fire and guns don't work.
- `Mermaid.cs`: `Leads` makes a guide, `Haunts` one who lives there. Friendly and can't be hurt. Colours are set per mermaid.
- `Shark.cs`: sleeps in a side room, hunts whoever passes z 72, turns away for 3 s after a bite (22 health) or a blow. 90 health.

Tests: `tests/swimming_test.tscn`, `tests/sunken_temple_test.tscn`.
