#!/usr/bin/env python3
"""Draws addons/pixel_style/sheet.png, the tiles that tools/nine_slice.mjs puts on models: tools/nine_tiles.py. Needs Pillow.
16 tiles of 64 x 64, each at most 10 colours: a rim of 8 pixels round a middle of 48 that repeats. A rim may be used from its outer edge inward
for any number of pixels, so line 0 is the edge, 1 and 2 what follows it. Tiles are shades only, 1 = the model's own colour (the material's tint is WHITE)."""
import random
from PIL import Image

WHITE = 1.8     # the brightest a tile can make a colour
out = __file__.rsplit("/", 2)[0] + "/addons/pixel_style/sheet.png"
sheet = Image.new("RGB", (256, 256))


def colour(shade, warm=0.0):
    rgb = (shade * (1 + warm), shade, shade * (1 - warm))
    def srgb(v): v = max(0, min(1, v / WHITE)); return round(255 * (12.92 * v if v <= 0.0031308 else 1.055 * v ** (1 / 2.4) - 0.055))
    return tuple(srgb(v) for v in rgb)


def tile(place, shades, middle, rim, seed=5, warm=0.0):
    """middle(x, y) for 48 x 48, rim(depth, along, side): numbers of shades. side: 0 top, 1 bottom, 2 left, 3 right"""
    random.seed(seed)
    inner = [[0] * 48 for _ in range(48)]
    middle(lambda x, y, s: inner[y % 48].__setitem__(x % 48, s))
    for y in range(64):
        for x in range(64):
            ends = [(y, x, 0), (63 - y, x, 1), (x, y, 2), (63 - x, y, 3)]
            depth, along, side = min(ends)
            s = inner[y - 8][x - 8] if depth > 7 else rim(depth, along, side)
            assert len(shades) <= 10
            sheet.putpixel((place % 4 * 64 + x, place // 4 * 64 + y), colour(shades[s], warm * (1 - min(shades[s], 1.3) / 1.3)))


def specks(dot, base, chances, size=(1, 1)):
    for y in range(48):
        for x in range(48): dot(x, y, base)
    for s, many in chances:
        for _ in range(many):
            x, y, w, h = random.randrange(48), random.randrange(48), random.randint(1, size[0]), random.randint(1, size[1])
            for i in range(w):
                for j in range(h): dot(x + i, y + j, s)


def wood(dot, joints=True):
    for board in range(6):
        base, joint = [3, 2, 3, 4, 2, 3][board], random.randrange(48) if joints else -1
        for y in range(48):
            for x in range(8): dot(board * 8 + x, y, 0 if x == 7 or y == joint else base + (x == 0) - (x == 6))
        for _ in range(7):
            x, y = random.randrange(1, 6), random.randrange(48)
            for g in range(random.randrange(3, 10)):
                if (y + g) % 48 != joint: dot(board * 8 + x, y + g, base - 1)


def stone(dot):
    for course in range(6):
        widths = random.choice([[11, 14, 12, 11], [14, 9, 14, 11], [12, 12, 10, 14], [16, 9, 12, 11]]); x = random.randrange(48)
        for w in widths:
            s = random.choice([2, 3, 3, 4])
            for i in range(w):
                for j in range(8): dot(x + i, course * 8 + j, 0 if i == w - 1 or j == 7 else s + (j == 0) - (j == 6) - (random.random() < .07))
            x += w


def shingle(dot):
    for course in range(8):
        for tab in range(6):
            s, shift = random.choice([2, 3, 3, 4]), (course % 2) * 4
            for i in range(8):
                for j in range(6): dot(tab * 8 + shift + i, course * 6 + j, 0 if i == 7 or j == 5 else s + (j == 4) - (j == 0))


def cloth(dot):
    for y in range(48):
        for x in range(48): dot(x, y, 2 + ((x + y) % 4 == 0) - ((x - y) % 8 == 3))


def rope(dot):
    for y in range(48):
        for x in range(48): dot(x, y, [3, 2, 1, 0][(x + y) % 4])


def steel(dot):
    specks(dot, 2, [(3, 26), (1, 22)], (1, 7))


def tread(dot):
    specks(dot, 2, [(1, 90), (3, 50)])


def steps(*shades):     # the rim's lines from the edge inward, the last one goes on
    return lambda depth, along, side: shades[min(depth, len(shades) - 1)]


def studs(*shades):     # with a light rivet in the second line
    return lambda depth, along, side: shades[-1] if depth == 1 and along % 12 == 6 else steps(*shades[:-1])(depth, along, side)


def stitches(depth, along, side): return 0 if depth == 0 else 4 if depth == 1 and along % 4 < 2 else 2
def grime(depth, along, side): return 0 if depth == 0 else 1 if depth == 1 or depth == 2 and along % 2 or depth == 3 and along % 5 == 1 else 2
def dressed(depth, along, side): return 5 if depth == 0 else 0 if depth == 7 or along % 8 == 7 else 4 if along // 8 % 2 else 3


tile(0, [1.0], lambda dot: specks(dot, 0, []), steps(0))
tile(1, [.34, .62, .82, 1.0, 1.2, 1.38, 1.65], wood, steps(6, 4, 1, 3), 11, 0.10)
tile(2, [.5, .8, 1.0, 1.22, 1.8, 1.7], lambda dot: specks(dot, 2, [(1, 22), (3, 16)], (2, 2)), studs(4, 1, 2, 5), 3)
tile(3, [.6, .84, 1.0, 1.16, 1.75], steel, steps(4, 1, 2), 8)
tile(4, [.55, .84, 1.0, 1.25, 1.7], lambda dot: specks(dot, 2, [(3, 22), (1, 26)], (2, 2)), steps(4, 1, 2), 9, 0.06)
tile(5, [.45, .78, 1.0, 1.2, 1.7], lambda dot: specks(dot, 2, [(1, 60), (3, 36)], (3, 2)), stitches, 4, 0.05)
tile(6, [.4, .68, .86, 1.0, 1.16, 1.34], stone, dressed, 7)
tile(7, [.55, .86, 1.0, 1.14], cloth, steps(0, 3, 1, 2), 2)
tile(8, [.62, .84, 1.0, 1.07], lambda dot: specks(dot, 2, [(3, 26), (1, 9)], (5, 3)), grime, 6, 0.05)
tile(9, [.42, .7, .85, 1.0, 1.15, 1.3, 1.6], shingle, steps(6, 4, 0, 3), 12)
tile(10, [.6, .82, 1.0, 1.25, 1.7], tread, steps(4, 1, 2), 13)
tile(11, [.55, .85, 1.1, 1.35], rope, steps(2))
tile(12, [.34, .62, .82, 1.0, 1.2, 1.38, 1.65], lambda dot: wood(dot, False), steps(6, 4, 1, 3), 21, 0.10)     # staves and poles
for empty in range(13, 16): tile(empty, [1.0], lambda dot: specks(dot, 0, []), steps(0))
sheet.save(out)
