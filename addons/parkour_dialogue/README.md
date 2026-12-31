# parkour_dialogue — module contract

Branching dialogue for the game, wrapping vendored Dialogue Manager
v4.3.0 (MIT, Nathan Hoad) at `addons/dialogue_manager/` (pinned, never
edited). Graph rules: [../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `DialogueService` (Node): `StartTalk(resource, cue, state)` — pauses
  the world, shows the balloon, restores pause/mouse/HUD on end.
  Refuses while `InDanger` (host-set func) returns true.
  With `WorldRuns` on nothing pauses: the host keeps the player still
  and films the talk. `LineShown`, `Spoke` and `Hushed` tell it when to
  cut and whose mouth moves.
  `Marks` may give a line as BBCode instead of the way it is written, and
  `Balloon.Above` and `LettersPerSecond` go with the line that is on: the
  host uses them for languages the player only half understands.
- `DialogueState` (RefCounted): the whitelist facade `.dialogue` files
  may read/write as `State.…`. Host syncs stats/class in before Talk.
- `Talkable` (Node3D): proximity prompt + interact key; host sets
  resource/cue and a `SyncState` callback.
- `SpeakerRegistry`: speaker id -> display name/colour.
- Content lives in `dialogue/**/*.dialogue` (plain text).

## Dependencies

- May reference: `DialogueManagerRuntime` (vendored addon) — this folder
  is its **only** consumer. No other addon, no `demo/` types; hosts
  inject stats/HUD/danger through callbacks and properties.
- Locked decisions (2026-12-26): Talk pauses in city/camp and is
  unavailable in danger; failed checks visible-disabled with the
  requirement shown; bottom panel + small portrait slot; text blips
  (phase 3), VO chapter beats only.

## Test

`tests/dialogue_test.tscn` headless: content parses, cues walk to END,
mutation/condition allowlist, no random lines in Talk content,
Charisma-12 visible-disabled below 12 / allowed at 12, mutation flag
changes the next conversation, Talk open/close restores pause/mouse/HUD.
Still manual: pad/mouse feel in the tavern, balloon look.
