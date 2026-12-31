# Recorded voices

A clip for every English line somebody says and every Japanese phrase of the lesson. `cast.json`: who has which voice. `lines.json`: what is in each clip.

- **A new or changed line:** write it, then run `tools/record_voices.py` (setup is at its top) and open Godot once to import. `tongue_test` names lines without a clip; in the game they are only read.
- **Our own languages** (`#tongue`): words the player knows are heard in English, the others in a real language that stands in for ours for now. Orcish is somebody speaking made-up words,
  Infernling Korean, Halfling Greek, Beastmen Bulgarian, Giant Hindi, Elven Arabic, word by word and without grammar. To replace one, change its `language`,
  `voice` or `words` under `tongues` in `cast.json` and run the script. A line without clips falls back to the voice made in code (`GlyphArt.cs`).
- **Your own made-up speech for a language:** put a sound file in `<models>/takes/`, name it as `take` under that language in `cast.json` and run the script. It is cut
  at the pauses, cleaned, and each run gets as many pieces as it has words. More speech means fewer repeats: Orcish has 9 pieces from six seconds. The words the player
  knows still come from `voice`. The take stays out of the repo.
- **Another voice for somebody:** change it in `cast.json` and run the script. [All voices](https://huggingface.co/hexgrad/Kokoro-82M/blob/main/VOICES.md).
- A number that changes while playing is on screen but not spoken.

Made with [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) through [kokoro-onnx](https://github.com/thewh1teagle/kokoro-onnx); The languages are made with [Supertonic 3](https://github.com/supertone-inc/supertonic) (OpenRAIL-M: say that the voices are machine-made), all but the unknown words of Orcish. Japanese is turned into sounds by [misaki](https://github.com/hexgrad/misaki).
