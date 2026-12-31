#!/usr/bin/env python3
"""Records what is spoken in the game with Kokoro, an open voice model, into demo/voices/<speaker>/<key>.ogg.

What is recorded: every line of a .dialogue file that is not in a language of our own (#tongue), what the companion says in demo/chapter1, the Japanese
phrases of the island lesson (not its five vowels: the model is no good at a sound on its own, LanguageVoice makes those), and "also" in demo/voices/cast.json, where each speaker's voice and speed stand too, and
"sounds" for a line the model says wrong. Only new and changed lines are recorded, and
clips nobody says any more are deleted. demo/voices/lines.json lists what is in each clip.

  python3 -m venv ~/voices && ~/voices/bin/pip install kokoro-onnx soundfile "misaki[ja]"
  In one folder, from https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.0: kokoro-v1.0.onnx, voices-v1.0.bin
  ~/voices/bin/python tools/record_voices.py <that folder>       (needs ffmpeg; --list only says what is missing)
"""
import hashlib, json, re, subprocess, sys, tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "demo/voices"


def key(text):
    """The same as SpokenLines.Key: numbers are left out, since they change while playing."""
    return hashlib.sha1(" ".join(re.sub(r"\{\{.*?\}\}|[0-9]+", " ", text).split()).encode()).hexdigest()[:12]


def lines(cast):
    for file in sorted((ROOT / "dialogue").rglob("*.dialogue")):
        for line in file.read_text(encoding="utf-8").splitlines():
            said = re.match(r"\s*([a-z_]+): (.+)", line)
            if said and "#tongue=" not in line:
                yield said[1], re.sub(r"\s*\[#.*?\]", "", said[2]).strip()
    for file in sorted((ROOT / "demo/chapter1").glob("*.cs")):
        for said in re.finditer(r'[Cc]ompany\??\.(?:Say|Shout)\("[^"]*", "([^"]+)"\)', file.read_text(encoding="utf-8")):
            yield "companion", said[1]
    lesson = (ROOT / "demo/language/LanguageCorner.cs").read_text(encoding="utf-8")
    for said in re.finditer(r'new\("[^"]*", "([^"]*[\u3040-\u30ff][^"]*)"', lesson):
        yield "japanese", said[1]
    yield from cast["also"]


def main():
    cast = json.loads((OUT / "cast.json").read_text(encoding="utf-8"))
    index = OUT / "lines.json"
    had = json.loads(index.read_text(encoding="utf-8")) if index.exists() else {}
    want = {}
    for who, text in lines(cast):
        if not re.search(r"\w", text):
            continue                                                    # "..." is silence
        if who not in cast["voices"]:
            sys.exit(f"No voice for {who}: add one to demo/voices/cast.json")
        voice, speed = cast["voices"][who]
        want[f"{who}/{key(text)}.ogg"] = {"voice": voice, "speed": speed, "text": text} | ({"sounds": cast["sounds"][text]} if text in cast["sounds"] else {})
    missing = [name for name, line in want.items() if had.get(name) != line or not (OUT / name).exists()]
    print(f"{len(want)} lines, {len(missing)} to record")
    if "--list" in sys.argv:
        print("\n".join(f"{name}  {want[name]['text']}" for name in missing))
        return
    if missing:
        record(Path(sys.argv[1]), {name: want[name] for name in missing})
    for name in had.keys() - want.keys():
        for file in (OUT / name, OUT / f"{name}.import"):
            file.unlink(missing_ok=True)
    index.write_text(json.dumps(dict(sorted(want.items())), ensure_ascii=False, indent="\t") + "\n", encoding="utf-8")


def record(models, todo):
    import numpy as np
    import soundfile as sf
    from kokoro_onnx import Kokoro
    from misaki import ja
    kokoro, japanese = Kokoro(str(models / "kokoro-v1.0.onnx"), str(models / "voices-v1.0.bin")), ja.JAG2P()
    for name, line in todo.items():
        parts = []
        # A gap to fill in is a pause
        for piece in re.split(r"_{2,}", line["text"]):
            if parts:
                parts.append(np.zeros(int(0.7 * 24000), np.float32))
            piece = " ".join(re.sub(r"\{\{.*?\}\}", " ", piece).split())
            if not re.search(r"\w", piece):
                continue
            spoken = dict(voice=line["voice"], speed=line["speed"])
            if line["voice"][0] == "j":
                sound, rate = kokoro.create(line.get("sounds") or japanese(piece + ("。" if parts else "")), is_phonemes=True, **spoken)
            else:
                sound, rate = kokoro.create(piece[0].upper() + piece[1:], lang="en-gb" if line["voice"][0] == "b" else "en-us", **spoken)
            parts.append(sound)
        (OUT / name).parent.mkdir(exist_ok=True)
        with tempfile.NamedTemporaryFile(suffix=".wav") as wav:
            sf.write(wav.name, np.concatenate(parts), rate)
            # One loudness for all
            subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav.name, "-af", "loudnorm=I=-20:TP=-2", "-ar", "24000", "-ac", "1", "-c:a", "libvorbis", "-q:a", "3", str(OUT / name)], check=True)
        print(name, line["text"], flush=True)


main()
