#!/usr/bin/env python3
"""The pictures of the open world's joined cells in one texture array, in the order of SHEETS in join_cells.gd.

  python3 tools/open_world/sheets.py      writes demo/open_world/textures/cells.webp: squares of 512 under one another"""
from pathlib import Path
from PIL import Image

AT = Path(__file__).resolve().parents[2] / "demo/open_world"
FROM = ["models/hexagons_medieval.png"] + [f"textures/{name}.png" for name in ("grass", "dirt", "planks", "cobble", "rock")]
out = Image.new("RGB", (512, 512 * len(FROM)))
for i, name in enumerate(FROM): out.paste(Image.open(AT / name).convert("RGB").resize((512, 512), Image.LANCZOS), (0, 512 * i))
out.save(AT / "textures/cells.webp", quality=92, method=6)
