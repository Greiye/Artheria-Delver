#!/usr/bin/env python3
"""Draws the pixel tiles of walls and timber into demo/textures: tools/pixel_tiles.py. 64 x 64, laid over 3.2 m: pixels of 5 cm. Needs Pillow.
A detailed photo shrunk to this size is only noise, so these are drawn. STONE and WOOD are the palettes: new tiles should use them too."""
import random
from PIL import Image

STONE = ["3b3a38", "55524c", "69655c", "7a7568", "8a8474", "9b9482"]
WOOD = ["2e2119", "46311f", "5a4029", "6b4d32", "7c5c3e"]
out = __file__.rsplit("/", 2)[0] + "/demo/textures/"
random.seed(4)


def tile(name, palette, paint):
    picture = Image.new("RGB", (64, 64), "#" + palette[0])
    paint(lambda x, y, shade: picture.putpixel((x % 64, y % 64), tuple(bytes.fromhex(palette[max(0, min(len(palette) - 1, shade))]))))
    picture.save(out + name + ".png")


def blocks(dot):
    """Courses of 40 cm, the top edge of a stone light and the bottom one dark"""
    for course in range(8):
        edges = [random.randrange(3, 9)]
        end = edges[0] + 64
        while edges[-1] < end - 9:
            edges.append(edges[-1] + random.choice([9, 11, 12, 14, 16]))
        if end - edges[-1] < 6:
            edges.pop()
        for left, right in zip(edges, edges[1:] + [end]):
            stone = random.choice([2, 2, 3, 3, 3, 4])
            for x in range(left, right - 1):
                for y in range(7):
                    shade = stone + (y == 0) - (y == 6) - (random.random() < 0.07)
                    dot(x, course * 8 + y, 0 if x in (left, right - 2) and y in (0, 6) else shade)


def planks(dot):
    """Upright boards of 40 cm, each with one joint"""
    for board in range(8):
        wood, joint = random.choice([2, 2, 3, 3]), random.randrange(64)
        for y in range(64):
            for x in range(8):
                dot(board * 8 + x, y, 0 if x == 7 or y == joint else wood + (x == 0) - (x == 6))
        for _ in range(9):
            x, y = random.randrange(1, 6), random.randrange(64)
            for grain in range(random.randrange(3, 10)):
                dot(board * 8 + x, y + grain, wood - 1)


tile("blocks_px", STONE, blocks)
tile("planks_px", WOOD, planks)


# 9-slice pictures for pixel_rim.gdshader: a rim of whole stones or rails, and a middle that wraps
RAIL = WOOD + ["8f6d4a"]
IRON = ["23252a", "3a3d44", "50545c", "6d727b"]
random.seed(7)     # its own, so that the tiles above stay as they are
def rgb(h): return tuple(bytes.fromhex(h))
def new(p): return Image.new("RGB", (64, 64), rgb(p[0]))
def stone_block(im, x0, y0, w, h, s):
    w = min(w, 65 - x0)
    for x in range(w - 1):
        for y in range(h - 1):
            k = s + (y == 0) - (y == h - 2) - (random.random() < .07)
            if x in (0, w - 2) and y in (0, h - 2): k = 0
            im.putpixel((x0 + x, y0 + y), rgb(STONE[max(0, min(5, k))]))
def stone():
    im = new(STONE)
    for c in range(6):                                  # the middle wraps every 48 px
        xs, e = [], random.randrange(0, 8)
        xs = random.choice([[11, 14, 12, 11], [14, 9, 14, 11], [12, 12, 10, 14], [16, 9, 12, 11]]); random.shuffle(xs)
        x = e
        for w in xs:
            s = random.choice([1, 2, 2, 3])
            tmp = Image.new("RGB", (w, 8), rgb(STONE[0])); stone_block(tmp, 0, 0, w, 8, s)
            for i in range(w):
                for j in range(8): im.putpixel((8 + (x + i) % 48, 8 + c * 8 + j), tmp.getpixel((i, j)))
            x += w
    for k in range(3):                                  # dressed stones along every edge
        for y in (0, 56): stone_block(im, 8 + k * 16, y, 16, 8, 4)
        for x in (0, 57):
            stone_block(im, x, 8 + k * 16, 8, 8, 5); stone_block(im, x, 16 + k * 16, 8, 8, 4)
            for y in range(8, 56): im.putpixel((7 if x == 0 else 56, y), rgb(STONE[0]))
    for x in (0, 56):
        for y in (0, 56):
            stone_block(im, x, y, 8, 8, 5)
    for i in range(64):                                 # worn, light outer edge
        im.putpixel((i, 0), rgb(STONE[5])); im.putpixel((0, i), rgb(STONE[4])); im.putpixel((63, i), rgb(STONE[4]))
    return im
def wood():
    """Rim of 4 px: a narrow rail, seven planks between, iron at the corners"""
    im = new(RAIL)
    for b in range(7):
        s, joint = [2, 1, 2, 3, 1, 2, 2][b], random.randrange(56)
        for y in range(56):
            for x in range(8):
                k = 0 if x == 7 or y == joint else s + (x == 0) - (x == 6)
                im.putpixel((4 + b * 8 + x, 4 + y), rgb(RAIL[k]))
        for _ in range(6):
            x, y = random.randrange(1, 6), random.randrange(56)
            for g in range(random.randrange(3, 9)): im.putpixel((4 + b * 8 + x, 4 + (y + g) % 56), rgb(RAIL[s - 1]))
    grain = {random.randrange(64) for _ in range(22)}
    for i in range(64):
        for d in range(4):
            c = rgb(RAIL[[5, 4, 3 - (i in grain), 0][d]])
            for at in ((d, i), (63 - d, i)) if 4 <= i < 60 else (): im.putpixel(at, c)
            for at in ((i, d), (i, 63 - d)): im.putpixel(at, c)
    for fx in (0, 1):                                   # iron corners with a nail
        for fy in (0, 1):
            for x in range(4):
                for y in range(4):
                    k = 2 if min(x, y) == 0 else 0 if max(x, y) == 3 else 1
                    if (x, y) == (1, 1): k = 3
                    im.putpixel((63 - x if fx else x, 63 - y if fy else y), rgb(IRON[k]))
    return im
stone().save(out + "../../addons/pixel_style/blocks_rim_px.png")
wood().save(out + "../../addons/pixel_style/planks_rim_px.png")
