#!/usr/bin/env python3
"""Draws the pixel tiles of walls and timber into demo/textures: tools/pixel_tiles.py. 64 x 64, laid over 3.2 m: pixels of 5 cm. Needs Pillow.
A detailed photo shrunk to this size is only noise, so these are drawn. STONE and WOOD are the palettes: new tiles should use them too."""
import random
from PIL import Image

# From dark to light, and from cool to warm with it: shade is blue from the sky, light is yellow from the sun
STONE = ["403f45", "575659", "6a6765", "7b766c", "8d8673", "a3997e"]
WARM = ["403f45", "5b5352", "756559", "897462", "9d866d", "b39b7c"]       # a few stones from another quarry
WOOD = ["2c2028", "483226", "5d402c", "725035", "8a6541"]
out = __file__.rsplit("/", 2)[0] + "/demo/textures/"
random.seed(4)


def tile(name, palette, paint):
    picture = Image.new("RGB", (64, 64), "#" + palette[0])
    paint(lambda x, y, shade, of=palette: picture.putpixel((x % 64, y % 64), tuple(bytes.fromhex(of[max(0, min(len(of) - 1, shade))]))))
    picture.save(out + name + ".png")


def blocks(dot):
    """Courses of 40 cm, which pixel_tile.gdshader lays in any order: each wraps by itself. Joints are soft, so that a wall is a quiet
    background: the light edge above and the dark one below are what one reads"""
    for course in range(8):
        edges = [random.randrange(3, 9)]
        end = edges[0] + 64
        while edges[-1] < end - 9:
            edges.append(edges[-1] + random.choice([9, 11, 12, 14, 16]))
        if end - edges[-1] < 6:
            edges.pop()
        for left, right in zip(edges, edges[1:] + [end]):
            stone, of = random.choice([2, 3, 3, 3]), WARM if random.random() < 0.14 else STONE
            chip = random.randrange(left, right) if random.random() < 0.3 else None
            for x in range(left, right):
                for y in range(8):
                    if y == 7 or x == right - 1:
                        shade = 0 if y == 7 and x < right - 2 else 1        # the shadow under a stone is deep, the joint beside it is not
                    else:
                        shade = stone + (y == 0) + (y == 0 and x == left + 1) - (y == 6)
                        if x in (left, right - 2) and y in (0, 6): shade = 1
                        elif chip and abs(x - chip) + y < 2: shade = stone - 1
                    dot(x, course * 8 + y, shade, of)
            if random.random() < 0.35:                                       # worn: a short mark, not loose dots
                x, y = random.randrange(left + 2, right - 4), random.randrange(2, 5)
                for i in range(3): dot(x + i, course * 8 + y, stone - 1, of)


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
random.seed(4)
tile("planks_px", WOOD, planks)


# Earth with pebbles and tufts, off the edges, as the shader turns each tile its own way. Starts from tools/pixel_ground.py's picture, so once only
def earth():
    picture = Image.open(out + "earth_px.png").convert("RGB")
    if len(picture.getcolors()) > 6: return
    random.seed(11)
    def dot(x, y, h): picture.putpixel((x, y), tuple(bytes.fromhex(h)))
    for _ in range(7):
        x, y, wide = random.randrange(5, 56), random.randrange(5, 57), random.choice([1, 2, 2, 3])
        for i in range(wide):
            dot(x + i, y, "a08a72"); dot(x + i, y + 1, "8d755e"); dot(x + i, y + 2, "7c5d47")
    for _ in range(3):
        x, y = random.randrange(5, 56), random.randrange(6, 57)
        for i, j in ((0, 0), (1, -1), (2, 0), (1, 1), (3, 1)): dot(x + i, y + j, random.choice(["7c7a4a", "6f6a42"]))
    picture.save(out + "earth_px.png")


earth()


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
            if x in (0, w - 2) and y in (0, h - 2): k = 1
            im.putpixel((x0 + x, y0 + y), rgb(STONE[max(0, min(5, k))]))
def stone():
    im = new(STONE[1:])
    for c in range(6):                                  # the middle wraps every 48 px
        xs, e = [], random.randrange(0, 8)
        xs = random.choice([[11, 14, 12, 11], [14, 9, 14, 11], [12, 12, 10, 14], [16, 9, 12, 11]]); random.shuffle(xs)
        x = e
        for w in xs:
            s = random.choice([2, 3, 3, 3])
            tmp = Image.new("RGB", (w, 8), rgb(STONE[1])); stone_block(tmp, 0, 0, w, 8, s)
            for i in range(w):
                for j in range(8): im.putpixel((8 + (x + i) % 48, 8 + c * 8 + j), tmp.getpixel((i, j)))
            x += w
    for k in range(3):                                  # dressed stones along every edge
        for y in (0, 56): stone_block(im, 8 + k * 16, y, 16, 8, 4)
        for x in (0, 57):
            stone_block(im, x, 8 + k * 16, 8, 8, 5); stone_block(im, x, 16 + k * 16, 8, 8, 4)
            for y in range(8, 56): im.putpixel((7 if x == 0 else 56, y), rgb(STONE[1]))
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
