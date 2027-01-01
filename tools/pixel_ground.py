#!/usr/bin/env python3
"""The pixel ground's pictures, from two Poly Haven photos (CC0): tools/pixel_ground.py <cobblestone_floor_08 jpg> <dirt_floor jpg>
Both become 64 x 64, which the shaders lay over 3.2 m: pixels of 5 cm. ground_noise: red = light and dark, green = ragged edges. Needs numpy and Pillow."""
import sys
import numpy as np
from PIL import Image

out = __file__.rsplit("/", 2)[0] + "/demo/textures/"
for photo, name, colours in ((sys.argv[1], "cobble_px", 10), (sys.argv[2], "earth_px", 6)):
    small = Image.open(photo).convert("RGB").resize((64, 64), Image.BOX)
    small.quantize(colours, method=Image.MEDIANCUT, dither=0).convert("RGB").save(out + name + ".png")
rng, n = np.random.default_rng(3), 256
k = np.fft.fftfreq(n) * n
far = np.hypot(*np.meshgrid(k, k))
def waves(f):
    a = np.fft.ifft2(np.fft.fft2(rng.normal(size=(n, n))) * np.exp(-(far / f) ** 2)).real
    return np.clip((a - a.mean()) / a.std() * 0.18 + 0.5, 0, 1)
Image.fromarray((np.dstack([waves(4), waves(14), np.zeros((n, n))]) * 255).astype("u1")).save(out + "ground_noise.png")
