# Enemy AI module backlog

## Animal quadruped (4-legged) behavior — spec only, not built (Michael, 2026-12-26)
States reserved in `MonsterBehavior.MonsterKind.Quadruped` (returns Idle until built).
- Gaits: idle / walk / trot / gallop, speed bands with turn-rate limits per gait (no instant yaw at gallop).
- Body: spine pitch/roll from acceleration, head look-at target, tail counter-sway; feet IK or procedural step cycle matched to gait phase.
- Combat: circle-strafe at trot, pounce (telegraph crouch -> leap arc -> recover), bite snap at close range, flee at low health, pack spacing (separation + flank slots).
- Senses: smell trail (last noise/scent positions), hearing radius like screecher, sight cone narrower than humanoids.
- Terrain: slope limit, ledge refusal unless pounce target, water slow.
- Tuning hooks: gait speeds, pounce range/cooldown, pack size, aggression.
