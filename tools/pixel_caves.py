#!/usr/bin/env python3
"""The pictures of the caves, the temple and the climbs, drawn in pixels of 5 cm into demo/chapter1/cave: tools/pixel_caves.py.
stone.gdshader lays them on by world position. Needs Pillow and numpy. Shade is cool and light is warm, as in pixel_tiles.py."""
import math
import random
from pathlib import Path
import numpy as np
from PIL import Image

OUT = Path(__file__).resolve().parents[1] / "demo/chapter1/cave"
def rgb(h): return tuple(bytes.fromhex(h))
random.seed(6)

# Ruins: courses of 80 cm, twice the yard's, of old blocks with cracks, pits and broken corners
RUIN = [rgb(h) for h in ("3b3a3d", "55524f", "686359", "777164", "878070", "99917d")]
ruin = Image.new("RGB", (64, 64))
def dot(x, y, shade): ruin.putpixel((x % 64, y % 64), RUIN[max(0, min(5, shade))])
for course, widths in enumerate(((22, 16, 26), (18, 27, 19), (28, 14, 22), (17, 24, 23))):
    left, top = random.randrange(64), course * 16
    for wide in widths:
        stone = random.choice([2, 3, 3, 4])
        bite = {c: random.choice([1, 1, 2, 3]) for c in range(4)}
        for x in range(wide):
            for y in range(16):
                if y == 15 or x == wide - 1: shade = 0 if y == 15 else 1
                else:
                    shade = stone + (y == 0) - (y == 14)
                    far = (x + y, wide - 2 - x + y, x + 14 - y, wide - 2 - x + 14 - y)
                    if any(far[c] < bite[c] for c in range(4)): shade = 1
                dot(left + x, top + y, shade)
        for _ in range(3):                                                  # worn patches and the light under them
            x, y, run = random.randrange(2, wide - 7), random.randrange(3, 12), random.randrange(3, 6)
            for i in range(run): dot(left + x + i, top + y, stone - 1); dot(left + x + i + 1, top + y + 1, stone + (i % 3 == 0))
        if random.random() < 0.55:                                          # a crack from the top, with a light side
            x = random.randrange(5, wide - 5)
            for y in range(random.randrange(5, 13)):
                dot(left + x, top + y, 1); dot(left + x + 1, top + y, stone + 1)
                x = max(3, min(wide - 4, x + random.choice([-1, 0, 0, 1])))
        left += wide
ruin.save(OUT / "ruin_px.png")

# Cave rock: broken faces that lean their own ways, 128 pixels for 6.4 m
rng = np.random.default_rng(8)
side, points = 128, 64
def waves(high):
    k = np.hypot(*np.meshgrid(np.fft.fftfreq(side) * side, np.fft.fftfreq(side) * side))
    a = np.fft.ifft2(np.fft.fft2(rng.normal(size=(side, side))) * np.exp(-(k / high) ** 2)).real
    return (a - a.mean()) / a.std()
at, lean = rng.uniform(0, side, (points, 2)), rng.normal(0, 0.085, (points, 2)) + (0, -0.05)
y, x = np.mgrid[0:side, 0:side]
bent = np.stack([x + waves(8) * 1.5, y + waves(8) * 1.5], -1)
away = (bent[:, :, None] - at[None, None] + side / 2) % side - side / 2
far = np.hypot(away[..., 0], away[..., 1] * 1.3)
which = far.argmin(-1)
mine = np.take_along_axis(away, which[..., None, None], 2)[:, :, 0]
shade = np.clip(np.round(2.1 + (mine * lean[which]).sum(-1) + rng.normal(0, 0.45, points)[which]), 1, 4).astype(int)
shade = np.where(which != np.roll(which, 1, 0), np.minimum(shade + 1, 4), shade)         # light along the top of a face, a crack below
shade = np.where(which != np.roll(which, -1, 0), 0, shade)
shade = np.where((which != np.roll(which, -1, 1)) & (shade > 0), 1, shade)
Image.fromarray(np.array([rgb(h) for h in ("36363c", "4c4a4a", "605b54", "756d60", "8b816f")], "u1")[shade]).save(OUT / "crag_px.png")

# Leaves: a spray in the left half, hanging ivy in the right, on cards of about 2 m. Dark ones first, light ones on top
LEAF = [rgb(h) for h in ("23301f", "33451f", "465a25", "5d702c", "7c8a3a")]
leaves = Image.new("RGBA", (128, 64), LEAF[2] + (0,))
def leaf(cx, cy, turn, long, shade, half):
    for px in range(int(cx - long), int(cx + long) + 1):
        for py in range(int(cy - long), int(cy + long) + 1):
            if not (half * 64 + 1 <= px < half * 64 + 63 and 1 <= py < 63): continue
            u, v = (px - cx) * math.cos(turn) + (py - cy) * math.sin(turn), (py - cy) * math.cos(turn) - (px - cx) * math.sin(turn)
            if abs(v) < (1 - abs(u) / long) * long * 0.55 + 0.25: leaves.putpixel((px, py), LEAF[max(0, min(4, shade + (v < -0.3) - (v > 0.9)))] + (255,))
for i in range(95):
    a, r = random.random() * math.tau, 27 * math.sqrt(random.random())
    leaf(32 + math.cos(a) * r, 32 + math.sin(a) * r, a + random.uniform(-1, 1), random.uniform(3, 4.6), 1 + i * 3 // 95, 0)
for i in range(85):
    y = 4 + 55 * random.random() ** 1.2
    leaf(96 + random.uniform(-1, 1) * (26 - y * 0.24), y, math.pi / 2 + random.uniform(-0.6, 0.6), random.uniform(3, 4.6), 1 + i * 3 // 85, 1)
leaves.save(OUT / "leaves.png")

# The fern's fronds must stay where its model looks for them, so its own picture is only made smaller, once
fern = Image.open(OUT / "fern_diff.png").convert("RGBA")
if fern.width > 128:
    a = np.asarray(fern, float); w = a[..., 3:] / 255
    def less(b): return b.reshape(128, 4, 128, 4, -1).mean((1, 3))
    cover, colour = less(w), less(a[..., :3] * w)
    colour = colour / np.maximum(cover, 1e-3)
    bright = colour @ (0.3, 0.6, 0.1)
    low, high = np.percentile(bright[cover[..., 0] > 0.3], (5, 95))
    green = np.array(LEAF, "u1")[np.clip(((bright - low) / (high - low) * 4 + 0.5).astype(int), 0, 4)]
    Image.fromarray(np.dstack([green, (cover[..., 0] > 0.3).astype("u1") * 255])).save(OUT / "fern_diff.png")
