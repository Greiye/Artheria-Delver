#!/usr/bin/env python3
"""Records what is spoken in the game with Kokoro, an open voice model, into demo/voices/<speaker>/<key>.ogg.

What is recorded: every line of a .dialogue file, what the companion says in demo/chapter1, the Japanese
phrases of the island lesson (not its five vowels: the model is no good at a sound on its own, LanguageVoice makes those), and "also" in demo/voices/cast.json, where each speaker's voice and speed stand too, and
"sounds" for a line the model says wrong. Only new and changed lines are recorded, and
clips nobody says any more are deleted. demo/voices/lines.json lists what is in each clip.

  python3 -m venv ~/voices && ~/voices/bin/pip install kokoro-onnx soundfile "misaki[ja]"
  In one folder, from https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.0: kokoro-v1.0.onnx, voices-v1.0.bin
  GODOT=<godot> ~/voices/bin/python tools/record_voices.py <that folder>       (needs ffmpeg and a built project; --list only says what is missing)

Lines in our own languages (#tongue) are recorded with Supertonic 3, one voice for both: the words the player knows in English, the others in the real
language that stands in for ours for now. "tongues" in cast.json has that language, the voice, and a word for each of the forty. To replace one, change it there.
  ~/voices/bin/pip install sherpa-onnx
  In the same folder, unpacked: https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/sherpa-onnx-supertonic-3-tts-int8-2026-05-11.tar.bz2
"""
import hashlib, json, os, re, subprocess, sys, tempfile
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


def runs(cast):
    """Every piece of a line in our languages, as tests/TongueRuns.cs lists them: English as it is, and the ids of our words after a ~."""
    with tempfile.TemporaryDirectory() as folder:
        file = Path(folder) / "runs.json"
        subprocess.run([os.environ["GODOT"], "--headless", "--path", str(ROOT), "res://tests/tongue_runs.tscn", "--", str(file)], check=True, capture_output=True)
        listed = json.loads(file.read_text(encoding="utf-8"))
    for who, text in listed:
        own = cast["tongues"][who]
        said = re.sub(r"[a-z]+", lambda word: own["words"][word[0]], text[1:]) if text[0] == "~" else text
        yield f"{who}/{key(text)}.ogg", {"voice": own["voice"], "speed": own["speed"], "language": own["language"] if text[0] == "~" else "en", "text": text, "said": said}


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
    want |= dict(runs(cast))
    missing = [name for name, line in want.items() if had.get(name) != line or not (OUT / name).exists()]
    print(f"{len(want)} lines, {len(missing)} to record")
    if "--list" in sys.argv:
        print("\n".join(f"{name}  {want[name]['text']}" for name in missing))
        return
    if missing:
        record(Path(sys.argv[1]), {name: want[name] for name in missing if "language" not in want[name]})
        record_tongues(Path(sys.argv[1]), {name: want[name] for name in missing if "language" in want[name]})
    for name in had.keys() - want.keys():
        for file in (OUT / name, OUT / f"{name}.import"):
            file.unlink(missing_ok=True)
    index.write_text(json.dumps(dict(sorted(want.items())), ensure_ascii=False, indent="\t") + "\n", encoding="utf-8")


def record_tongues(models, todo):
    if not todo:
        return
    import numpy as np
    import sherpa_onnx as sherpa
    import soundfile as sf
    at = next(models.glob("sherpa-onnx-supertonic-3*"))
    parts = {part: str(at / f"{part}.int8.onnx") for part in ("duration_predictor", "text_encoder", "vector_estimator", "vocoder")}
    voices = sherpa.OfflineTtsSupertonicModelConfig(**parts, tts_json=str(at / "tts.json"), unicode_indexer=str(at / "unicode_indexer.bin"), voice_style=str(at / "voice.bin"))
    tts = sherpa.OfflineTts(sherpa.OfflineTtsConfig(model=sherpa.OfflineTtsModelConfig(supertonic=voices, num_threads=4)))
    for name, line in todo.items():
        how = sherpa.GenerationConfig()
        how.sid, how.speed, how.num_steps, how.extra = line["voice"], line["speed"], 8, {"lang": line["language"]}
        made = tts.generate(line["said"], how)
        sound, rate = np.array(made.samples, np.float32), made.sample_rate
        heard = np.flatnonzero(abs(sound) > 0.01)
        sound = sound[max(0, heard[0] - rate // 50):heard[-1] + rate // 25]
        # The pieces follow one another in a line, so all are equally loud and the pause comes with them
        sound *= min(0.1 / np.sqrt(np.mean(sound[abs(sound) > 0.01] ** 2)), 0.9 / abs(sound).max())
        pause = 0.4 if line["text"][-1] in ".!?" else 0.12 if line["text"].endswith(",") else 0.03
        (OUT / name).parent.mkdir(exist_ok=True)
        with tempfile.NamedTemporaryFile(suffix=".wav") as wav:
            sf.write(wav.name, np.concatenate([sound, np.zeros(int(pause * rate), np.float32)]), rate)
            subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav.name, "-ar", "24000", "-ac", "1", "-c:a", "libvorbis", "-q:a", "3", str(OUT / name)], check=True)
        print(name, line["said"], flush=True)


def record(models, todo):
    if not todo:
        return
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
