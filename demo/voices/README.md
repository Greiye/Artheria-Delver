# Recorded voices

A clip for every English line somebody says and every Japanese phrase of the lesson. `cast.json`: who has which voice. `lines.json`: what is in each clip.

- **A new or changed line:** write it, then run `tools/record_voices.py` (setup is at its top) and open Godot once to import. `tongue_test` names lines without a clip; in the game they are only read.
- **Another voice for somebody:** change it in `cast.json` and run the script. [All voices](https://huggingface.co/hexgrad/Kokoro-82M/blob/main/VOICES.md).
- A number that changes while playing is on screen but not spoken.

Made with [Kokoro-82M](https://huggingface.co/hexgrad/Kokoro-82M) through [kokoro-onnx](https://github.com/thewh1teagle/kokoro-onnx); Japanese is turned into sounds by [misaki](https://github.com/hexgrad/misaki).
