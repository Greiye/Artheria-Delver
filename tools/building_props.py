#!/usr/bin/env python3
"""Brings Artheria-Architect's furnishings over: writes addons/building_module/props/props.json and copies in the models
that this repository doesn't have yet. One that is here already, in any folder, is pointed at instead.

    python3 tools/building_props.py <Artheria-Architect folder> [godot]

Run it after Architect gets or changes a furnishing. Stdlib only.
"""
import hashlib
import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent.parent
PROPS = HERE / "addons/building_module/props"
KITS = {"dungeon": "kaykit-dungeon.png", "town": None}      # have a texture of their own
# Architect's copy of a model of ours, centred on its footprint and with Architect's texture tiles: ours is drawn
TOWN = {"house-a": "home_a", "house-b": "home_b", "ruined-house": "ruin", "town-wall": "wall", "stone-fence": "stone_fence", "long-crate": "crate_long",
        "rock-a": "rock_a", "rock-b": "rock_b", "rock-c": "rock_c", "lily-pad": "lily"}
OURS = {"ruin/sentinel": "demo/chapter1/props/monster-sentinel.glb", "ruin/sentinel-brute": "demo/chapter1/props/monster-sentinel-brute.glb",
        "training/stone-arch": "demo/training/models/arch.glb", "training/target-tree": "demo/training/models/target-tree.glb",
        "training/timber-tower": "demo/training/models/timber-tower.glb"}


def ours(model):
    kit, name = model.split("/")
    if kit == "town":
        return f"demo/open_world/meshes/{TOWN.get(name, name)}.res"
    if kit == "ruin" and name.startswith("ruin-") and name != "ruin-teal-pool":      # that one is the same file in both
        return f"demo/chapter1/props/{name}.glb"
    return OURS.get(model) or (f"demo/chapter1/props/floor2-{name}.glb" if kit == "ruin" and name != "ruin-teal-pool" else None)


def same(path):
    return hashlib.sha1(path.read_bytes()).hexdigest()


def main():
    architect, godot = Path(sys.argv[1]).resolve(), sys.argv[2] if len(sys.argv) > 2 else "godot"
    with tempfile.TemporaryDirectory() as tmp:
        raw = Path(tmp) / "props.json"
        subprocess.run([godot, "--headless", "--path", str(architect), "-s", "tools/export-props.gd", "--", str(raw)], check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        table = json.loads(raw.read_text())
    here = {}
    for path in sorted(HERE.glob("**/*.glb")):
        if ".godot" not in path.parts:
            here.setdefault(same(path), path)
    copied = 0
    for row in table.values():
        model = row["model"]
        kit, name = model.split("/")
        source = architect / "assets/props" / f"{model}.glb"
        own = PROPS / f"{name}.glb" if kit == "dungeon" else HERE / ours(model) if ours(model) else here.get(same(source))
        if own is None:
            own = PROPS / kit / f"{name}.glb"
            own.parent.mkdir(exist_ok=True)
            shutil.copyfile(source, own)
            here[same(own)] = own
            copied += 1
        if not own.exists():
            sys.exit(f"{model}: {own} is missing")
        row["model"] = own.relative_to(HERE).as_posix()
        if kit not in KITS and not ours(model):
            row["tiles"] = True      # coloured by Architect's sheet, see prop.gdshader
        elif ours(model):
            row["centred"] = True    # its origin is its own: put the middle of its footprint where Architect has it
    rows = ",\n".join(f"{json.dumps(k)}: {json.dumps(table[k], separators=(',', ':'))}" for k in sorted(table))
    (PROPS / "props.json").write_text("{\n" + rows + "\n}\n")
    print(f"{len(table)} furnishings, {copied} models copied in")


if __name__ == "__main__":
    main()
