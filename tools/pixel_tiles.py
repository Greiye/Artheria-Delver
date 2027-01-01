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
