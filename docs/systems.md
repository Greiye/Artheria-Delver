# Systems screen (toggle systems on and off)

RimWorld-style switches, inside the game. No separate launcher, no MMO framing:
the point is turning whole systems on and off.

Open it from **Systems** on the start menu, or **Systems** in the pause menu.

## The rules

- Every system has an ID card (`demo/systems/SystemCards.cs`): name, what it
  does, what it needs, what it cannot run with, restart-or-live, its settings.
  Only systems that exist get a card. The WIP professions (Sword-rider,
  Literal Trickster) have one (`wip-professions`, default on): off, the
  fenced WIP bay in the training range is not built.
- **Pending vs active.** The screen edits the pending set, saved in
  `user://options.cfg` (`systems` section, same file as options/bindings).
  The active set is what this run loaded. Big systems (classes, enemies, the
  chapter, monsters, loot, torch, building, props...) apply on **restart**;
  the banner says when one is owed. Live systems (body parts, hit impact,
  sound, meters, slow motion, capture, debug) apply at once.
- **Dependencies.** Turning a system on turns its needs on and says so.
  Turning a need off turns everything standing on it off and says so. A
  system whose need is off is greyed with the reason on its switch.
- **Conflicts** refuse with a plain warning. One pair today: Tavern campaign
  vs Chapter 1 (the chapter runs its own tavern).
- **Core** (movement) is listed so the list is whole, and locked on.
- **Presets:** Chapter 1, Training, WIP Test (everything + debug),
  Performance (lean set), Explore (no combat).
- **Profile memory.** Entering a module stamps the set into the `profile`
  section. Coming back with a different set warns on the start menu and on
  the Systems screen, with a button to go back to the profile's set.
- **Per-system settings** sit on the card (torch burn time, monster damage,
  noise radius, trap damage, healing, combat weight, master volume...),
  saved in the `system_settings` section. Systems without a card setting say
  their fine settings live in the pause menu.
- **Error log names the system:** `[systems:<id>] ...` via
  `SystemRegistry.Log/Run`. System start-up work is wrapped in `Run`, so a
  failure names its system instead of taking the scene down silently.

## What "off" actually does

Off means **not made** where the making is a clear gate:

- Chapter 1 modules refuse to start; `Chapter1.Open` refuses.
- Dungeon monsters, loot, torch/brazier lights, noise/map labels are never
  created (`Chapter1Systems` makers are skipped).
- Props are never placed. Crafting/building/arena/weapons modules refuse to
  start from the menu. The tavern campaign button refuses.

Off means **gated** where the parts are already built into the player
(`SystemRegistry.Enforce`, run when a scene's pause menu settles and after a
live flip): enemies/allies are switched off, enemy minds stop learning, body
parts collapse to one bar, hit impact/sound/meters/slow-motion/debug follow
their switch, the capture tool stops processing. The classes/weapons code
itself is still in the build; their entry points are what close.
