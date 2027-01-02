"""Paints addons/parkour_classes/marks/body_marks.png, every mark a body can show in one picture: python3 tools/body_marks.py
128 x 256, 32 cells of 32, 0.6 cm a pixel; the last 16 are free for marks to come. Cells 0 to 9 are folds of cloth, read by the shader: R = shade (128 is none), G = how far the
joint must bend before that pixel shows. Cells 10 to 14 are stamps, read by WoundMarks: R = how much of it goes on there."""
import pathlib
import numpy as np
from PIL import Image

N = 32
OUT = pathlib.Path(__file__).resolve().parent.parent / "addons/parkour_classes/marks/body_marks.png"
A = np.zeros((8 * N, 4 * N, 3), "u1")
A[..., 0], A[..., 1] = 128, 255


def fold(cell, a, m, b, t0, t1, w=1.0):
    """A curve from a through m to b, in 16ths of a cell, that shows from bend t0 in its middle and t1 at its ends. w = how deep."""
    oy, ox, s = cell // 4 * N, cell % 4 * N, N / 16
    for x in range(int(a[0] * s), int(b[0] * s)):
        X = (x + 0.5) / s
        e = abs(2 * (X - a[0]) / (b[0] - a[0]) - 1)
        y = s * sum((X - q[0]) * (X - r[0]) / ((p[0] - q[0]) * (p[0] - r[0])) * p[1] for p, q, r in ((a, m, b), (m, a, b), (b, a, m)))
        y, t, high = int(y), int(255 * (t0 + (t1 - t0) * e)), max(1, round(w * s * 0.8 * (1 - e * e)))

        def put(at, shade, when):
            if 1 <= at < N - 1 and A[oy + at, ox + x, 0] != 20:
                A[oy + at, ox + x, :2] = (shade, min(when, 250))

        put(y - 1, 200, t + 25)
        for k in range(high):
            put(y + k, 20 if w >= 1 and e < 0.5 and k < max(1, high - 1) else 70, t + k * 12)
        put(y + high, 70, t + 30)


# 0 elbow, inside; 1 outside
fold(0, (2, 6.5), (8, 8.2), (14, 6.5), .08, .40, 1.3); fold(0, (3, 3), (8, 4.6), (13, 2.4), .45, .8); fold(0, (3, 12.6), (8, 11.4), (14, 13), .35, .7)
fold(1, (2, 4), (5, 6), (8, 6.5), .5, .85, .8); fold(1, (8, 10), (11, 10.5), (14, 13), .6, .9, .8)
# 2 knee, front; 3 back
fold(2, (0, 3), (3, 5), (6, 5.8), .35, .7); fold(2, (10, 5.8), (13, 5), (16, 3), .35, .7); fold(2, (1, 13), (5, 11), (8, 11), .5, .85, .8); fold(2, (9, 12.4), (12, 12), (15, 14), .6, .9, .8)
fold(3, (0, 7), (8, 9), (16, 7), .08, .35, 1.4); fold(3, (2, 3), (9, 5), (15, 3.6), .35, .65); fold(3, (1, 13), (7, 12), (14, 13.4), .3, .65)
# 4 hip, front (left = the crotch); 5 back
fold(4, (0, 11), (7, 8), (15, 3), .12, .5, 1.4); fold(4, (1, 13.6), (8, 11.6), (15, 8), .4, .75); fold(4, (3, 6), (7, 4), (11, 2), .6, .9, .8)
fold(5, (1, 8), (7, 10.4), (15, 8.4), .12, .5, 1.2); fold(5, (4, 12.6), (9, 13.4), (14, 12), .5, .85, .8)
# 6 waist, front; 7 back, slanted by a twist
fold(6, (0, 8), (5, 9.6), (11, 9), .15, .5, 1.2); fold(6, (6, 12.6), (11, 12.6), (16, 11), .3, .65); fold(6, (5, 5), (10, 5.4), (16, 4), .5, .85, .8)
fold(7, (0, 11), (5, 10), (11, 6.5), .2, .55, 1.2); fold(7, (5, 14), (10, 12.4), (16, 8.5), .35, .7); fold(7, (0, 6), (3, 5), (7, 2.5), .55, .85, .8)
# 8 shoulder, front (left = the chest), out of the armpit; 9 back
for c in (8, 9):
    fold(c, (1, 7), (7, 8.4), (13, 12), .15, .55, 1.2); fold(c, (3, 2.5), (8, 4.6), (13, 8.4), .45, .8); fold(c, (0, 12), (5, 11.8), (10, 14), .35, .75, .8)

rng = np.random.default_rng(7)
y, x = np.mgrid[0:N, 0:N] * 2 / (N - 1) - 1


def noise(rough):
    """Smooth noise from 0 to 1, rough lumps across"""
    small = Image.fromarray((rng.random((rough, rough)) * 255).astype("u1"))
    return np.asarray(small.resize((N, N), Image.BICUBIC)) / 255.0


def stamp(cell, much):
    A[cell // 4 * N:cell // 4 * N + N, cell % 4 * N:cell % 4 * N + N, 0] = np.clip(much, 0, 1) * 255


r = np.hypot(x, y)
stamp(10, np.where(np.abs(y) < .2 * (1 - x * x) * (.7 + .6 * noise(8)), 1, .42 * (np.abs(y) < .46 * (1 - x * x))) * (np.abs(x) < .97))  # a gash, lengthwise
stamp(11, np.where(r < .42, 1, .42 * (r < .8 * (.8 + .4 * noise(6)))))                                                                # a hole
stamp(12, np.where(r < 1, np.exp(-r * r * 2.4) * (.7 + .6 * noise(7)), 0) * np.clip((1 - r) * 5, 0, 1))                               # a bruise
stamp(13, np.clip((1 - r * (.7 + .7 * noise(9))) * 2, 0, 1))                                                                          # blood soaking out
stamp(14, .25 + .75 * noise(10) * (.6 + .8 * rng.random((N, N))))                                                                     # mud, as it clings
edge = (1 - x * x) ** .7 * (.45 + .75 * rng.random(N)[None, :].repeat(N, 0) * .5 + .35 * noise(7))
stamp(15, np.where(np.abs(y) < edge * .8 - .1, 1, .42 * (np.abs(y) < edge)))                                                           # cloth torn open, and its frayed edge
Image.fromarray(A).save(OUT)
