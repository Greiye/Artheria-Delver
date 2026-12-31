# Languages

- `Tongue.cs`: what a language is (sounds, voice, script, forty words) and `Hear`: a line of plain English as somebody hears it who knows some of the words.
- `Elven.cs`, `RaceTongues.cs`: the words. `ElvenScript.cs`, `RaceScripts.cs`: how each is written. `GlyphArt.cs`: the voice.
- `SpeakersRing.cs`: Works In Progress > Speakers' ring, one of each people to talk to.

**An NPC that speaks one:** write the line in plain English in its `.dialogue` file and add `[#tongue=Orcish]`. It is spoken (known words in English, the rest in a stand-in language: `demo/voices/README.md`, run its script after writing a line), stands over the subtitle in its
script, and the player reads the words they know in English and the others as they are said. Use the words in `Vocabulary` (`Tongue.cs`): `tongue_test` names any
that no language has. An answer that takes understanding: `[if KnowsLore("Orcish: Warnings") /]`.

**Learning:** the first talk with a speaker opens the language's branch in the skill tree, and each group of eight words is a skill there.

**A new language:** an entry in `RaceTongues.All` (sounds, a voice, forty words) and a drawing function in `RaceScripts`. For recorded voices it also needs an entry under `tongues` in `demo/voices/cast.json`. The skill tree, voice, subtitles and tests take it from there.

**English and Japanese** are recorded: see `demo/voices/README.md`.
