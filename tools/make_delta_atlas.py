#!/usr/bin/env python3
"""Procedural Delta-style texture atlas: 512x512, 8x8 grid of 64px tiles.

Original chunky low-res tiles (Artheria medieval translation of the Delta
look), drawn at 32x32 and upscaled x2 nearest so texels stay chunky.
Deterministic. Run: python3 tools/make_delta_atlas.py
Writes demo/textures/delta_atlas.png and prints tile index + avg luminance.
"""
import random
from PIL import Image, ImageDraw

T = 32  # drawn size per tile, upscaled to 64


def shade(c, f):
    return tuple(max(0, min(255, int(v * f))) for v in c)


def tile(base, seed, pattern):
    rng = random.Random(seed)
    img = Image.new("RGB", (T, T), base)
    d = ImageDraw.Draw(img)
    # chunky noise speckle everywhere (baked grime)
    for _ in range(260):
        x, y = rng.randrange(T), rng.randrange(T)
        d.point((x, y), shade(base, rng.choice([0.72, 0.85, 1.12, 1.25])))
    pattern(d, base, rng)
    return img.resize((64, 64), Image.NEAREST)


def mortar(rows=4, cols=2):
    def p(d, base, rng):
        dark, lite = shade(base, 0.55), shade(base, 1.18)
        for r in range(rows + 1):
            y = r * T // rows
            d.line([(0, y), (T, y)], dark)
            if y + 1 < T:
                d.line([(0, y + 1), (T, y + 1)], lite)
        for r in range(rows):
            off = (r % 2) * T // (cols * 2)
            for c in range(cols + 1):
                x = (c * T // cols + off) % T
                d.line([(x, r * T // rows), (x, (r + 1) * T // rows)], dark)
    return p


def cracks(d, base, rng):
    dark = shade(base, 0.45)
    for _ in range(5):
        x, y = rng.randrange(T), rng.randrange(T)
        for _ in range(14):
            d.point((x, y), dark)
            x = max(0, min(T - 1, x + rng.choice([-1, 0, 1])))
            y = max(0, min(T - 1, y + rng.choice([0, 1])))


def blobs(color, n=26, r=3):
    def p(d, base, rng):
        for _ in range(n):
            x, y = rng.randrange(T), rng.randrange(T)
            d.ellipse([x, y, x + rng.randrange(2, r + 2), y + rng.randrange(2, r)], shade(color, rng.uniform(0.7, 1.25)))
    return p


def planks(horizontal=True):
    def p(d, base, rng):
        dark, lite = shade(base, 0.55), shade(base, 1.2)
        for i in range(4):
            a = i * 8
            if horizontal:
                d.line([(0, a), (T, a)], dark); d.line([(0, a + 1), (T, a + 1)], lite)
                for _ in range(7):  # grain
                    y = a + rng.randrange(2, 8); x = rng.randrange(20)
                    d.line([(x, y), (x + rng.randrange(4, 12), y)], shade(base, 0.8))
            else:
                d.line([(a, 0), (a, T)], dark); d.line([(a + 1, 0), (a + 1, T)], lite)
                for _ in range(7):
                    x = a + rng.randrange(2, 8); y = rng.randrange(20)
                    d.line([(x, y), (x, y + rng.randrange(4, 12))], shade(base, 0.8))
    return p


def grate(d, base, rng):
    dark, lite = shade(base, 0.4), shade(base, 1.35)
    for i in range(0, T, 8):
        d.rectangle([i, 0, i + 2, T], lite)
        d.rectangle([0, i, T, i + 2], shade(base, 1.1))
        d.rectangle([i + 3, 0, i + 7, T], dark)


def roof(d, base, rng):
    dark, lite = shade(base, 0.6), shade(base, 1.25)
    for r in range(4):
        y = r * 8
        d.line([(0, y), (T, y)], dark); d.line([(0, y + 1), (T, y + 1)], lite)
        for c in range(4):
            x = (c * 8 + (r % 2) * 4) % T
            d.line([(x, y), (x, y + 8)], dark)


def runes(glow):
    def p(d, base, rng):
        for _ in range(7):
            x, y = rng.randrange(2, 26), rng.randrange(2, 26)
            d.line([(x, y), (x, y + 5)], glow)
            d.line([(x, y + 1), (x + rng.choice([-3, 3]), y + 3)], glow)
            d.point((x, y - 1), shade(glow, 1.3))
    return p


def strip(glow):
    def p(d, base, rng):
        d.rectangle([0, 12, T, 19], shade(glow, 0.55))
        d.rectangle([0, 14, T, 17], glow)
        d.rectangle([0, 15, T, 16], shade(glow, 1.45))
    return p


def weave(d, base, rng):
    for y in range(0, T, 4):
        d.line([(0, y), (T, y)], shade(base, 0.8))
    for x in range(0, T, 4):
        d.line([(x, 0), (x, T)], shade(base, 1.08))


def waves(d, base, rng):
    for _ in range(16):
        y, x = rng.randrange(T), rng.randrange(18)
        d.line([(x, y), (x + rng.randrange(5, 14), y)], shade(base, rng.choice([0.75, 1.3])))


def coins(d, base, rng):
    for _ in range(46):
        x, y = rng.randrange(T - 4), rng.randrange(T - 4)
        d.ellipse([x, y, x + 4, y + 3], shade(base, rng.uniform(0.75, 1.35)), outline=shade(base, 0.55))


STONE = (107, 111, 102); DARK = (62, 66, 68); WOOD = (122, 88, 54)
TILES = [
    ("stone_block", STONE, mortar()),
    ("cracked_stone", (96, 100, 94), lambda d, b, r: (mortar()(d, b, r), cracks(d, b, r))),
    ("cave_rock", (74, 76, 74), blobs((52, 54, 52), 34, 5)),
    ("cobble_floor", (92, 94, 90), blobs((70, 72, 68), 40, 6)),
    ("wood_planks", WOOD, planks(True)),
    ("wood_dark", (84, 60, 38), planks(False)),
    ("bark", (86, 66, 46), planks(False)),
    ("dirt", (96, 76, 54), blobs((74, 58, 40), 30, 4)),
    ("moss_ground", (74, 104, 58), blobs((52, 82, 40), 36, 5)),
    ("grass", (88, 128, 62), blobs((64, 102, 44), 30, 3)),
    ("plaster", (178, 162, 132), blobs((156, 140, 112), 18, 5)),
    ("roof_tile", (150, 84, 58), roof),
    ("brick", (140, 82, 66), mortar(6, 3)),
    ("metal_grate", (96, 104, 110), grate),
    ("rust_metal", (128, 84, 56), blobs((96, 58, 36), 30, 4)),
    ("iron_plate", (104, 112, 120), mortar(2, 2)),
    ("gold", (196, 154, 52), coins),
    ("rune_stone", (70, 76, 80), runes((64, 230, 214))),
    ("emissive_cyan", (24, 44, 46), strip((64, 230, 214))),
    ("emissive_amber", (48, 36, 20), strip((255, 176, 64))),
    ("emissive_red", (48, 24, 22), strip((255, 72, 56))),
    ("cloth_red", (138, 44, 40), weave),
    ("canvas", (168, 150, 116), weave),
    ("sand", (196, 172, 122), waves),
    ("snow", (222, 228, 232), blobs((198, 208, 216), 16, 5)),
    ("water_teal", (36, 110, 112), waves),
    ("lava", (120, 44, 20), blobs((255, 120, 32), 24, 4)),
    ("bone", (206, 196, 168), blobs((178, 166, 136), 14, 4)),
    ("leather", (110, 74, 48), blobs((88, 58, 36), 20, 5)),
    ("thatch", (160, 132, 74), planks(False)),
    ("stone_dark", DARK, mortar()),
    ("marble", (196, 198, 196), waves),
]
# 32 variants: tinted re-seeds of the first 32 so no atlas cell is empty.
for i in range(32):
    name, base, pat = TILES[i]
    TILES.append((name + "_v", shade(base, 0.88 if i % 2 else 1.1), pat))

atlas = Image.new("RGB", (512, 512))
for i, (name, base, pat) in enumerate(TILES):
    t = tile(base, 1000 + i * 37, pat)
    atlas.paste(t, ((i % 8) * 64, (i // 8) * 64))
    px = list(t.getdata())
    lum = sum(0.2126 * r + 0.7152 * g + 0.0722 * b for r, g, b in px) / len(px) / 255
    print(f"{i:2d} {name:16s} lum={lum:.3f}")
atlas.save("demo/textures/delta_atlas.png", optimize=True)
print("wrote demo/textures/delta_atlas.png")
