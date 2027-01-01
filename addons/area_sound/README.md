# Area sound

What a place sounds like, and music that knows when to be quiet. Needs `parkour_movement` for the volume buses.

| Class | What it is |
|---|---|
| `SoundPlace` | A bed that loops, how much it echoes, and the pieces that fit. No pieces means no music there |
| `SoundArea` | A box put there by hand. It is asked what it sounds like now, so a place can differ by the part of the day or the story. The smallest box counts |
| `SoundSpot` | A fire, a drip, a river (`Nearest`). The nearest six are heard, duller with a wall before them |
| `AreaSounds` | One for the player. Fades the beds, chooses when to play |

When there is music: 5 s after coming somewhere new (10 minutes away make it new again), then once more after 3 to 5 minutes of quiet. It waits while people talk, stops for a fight, is quiet
for 40 s at least after one, and fades when the next place has other pieces. `Sting` is for moments of the story. All of them are properties of `AreaSounds`.

The game's own places are in `demo/SoundPlaces.cs`. To add one: a `SoundPlace` there, and a `SoundArea` where it is built. Test: `tests/places_sound_test.tscn`. Clip with sound: `tools/sounds/film.sh`.
