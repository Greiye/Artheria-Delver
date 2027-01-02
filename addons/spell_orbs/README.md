# spell_orbs

Sonar and Lidar orbs: dark while held, revealed by use. The Magic Missile orb: a bolt that bends toward whoever is looked at.

- Hold LB: weapon wheel. RB: page to the orbs. Right stick picks, letting go equips. Tap LB: holster or draw last.
- Hold RT (or left mouse): raise the orb. Release: use.
- Sonar: 30 mana, 40 m ping. Lidar: 20 mana, 30 degree half-angle cone, dots last 10 s. Magic Missile: 15 mana, settings in MissileSpell.cs; the host flies it (SpellOrbRig.Cast). Mana 100, regrows 5/s.

Test: `godot --headless --fixed-fps 60 --path . res://tests/spell_orb_test.tscn`
