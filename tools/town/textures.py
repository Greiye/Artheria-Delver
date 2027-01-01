#!/usr/bin/env python3
"""All surfaces of the town in one texture array, so that every house is one material and one draw call.

  python3 tools/town/textures.py <the Textures folder of Quaternius' Medieval Village MegaKit (CC0)>

Writes demo/town/sheets.webp: squares of 512 under one another, in the order of SHEETS in tools/town/kit.gd. No normal maps: the stones and boards
are painted with their light. What should take a colour (roof tiles, painted wood) is grey here."""
import sys
from pathlib import Path
from PIL import Image
import numpy as np

KIT, OUT, SIDE = Path(sys.argv[1]), Path(__file__).resolve().parents[2] / "demo/town/sheets.webp", 512
WARM = {"UnevenBrick": (1.16, 1.05, 0.84), "Brick": (1.1, 1.03, 0.92), "RockTrim": (1.08, 1.02, 0.92), "Plaster": (1.14, 1.12, 1.06)}


def sheet(name):
    color = np.asarray(Image.open(next(KIT.rglob(f"T_{name}_BaseColor.png"))).convert("RGB").resize((SIDE, SIDE), Image.LANCZOS)).astype(float)
    return color * WARM.get(name, (1, 1, 1))


def grey(color, mean):
    flat = color.max(axis=2, keepdims=True).repeat(3, 2)
    return flat * mean / flat.mean()


wood = sheet("WoodTrim")
# Its dark strip four times over, each row moved along: a floor
strip = wood[int(SIDE * 0.33):int(SIDE * 0.6)]
strip = np.asarray(Image.fromarray(strip.clip(0, 255).astype("uint8")).resize((SIDE, SIDE // 4), Image.LANCZOS)).astype(float)
strip[:2] *= 0.45
planks = np.concatenate([np.roll(strip, i * 197, axis=1) * (1, 0.93, 1.05, 0.97)[i] for i in range(4)])
painted = wood.mean(axis=2, keepdims=True).repeat(3, 2) * 1.9 + 30

sheets = [np.full((SIDE, SIDE, 3), 255.0), sheet("Plaster"), sheet("UnevenBrick"), grey(sheet("RoundTiles"), 190), wood, painted, sheet("RockTrim"), sheet("Brick"), planks, grey(planks, 200)]
Image.fromarray(np.concatenate(sheets).clip(0, 255).astype("uint8")).save(OUT, quality=88, method=6)
print(OUT, len(sheets), "sheets", OUT.stat().st_size // 1024, "KB")
