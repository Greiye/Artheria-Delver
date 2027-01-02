#!/usr/bin/env python3
# The open world's heights, made once: the land, then level places for what was built, then the roads. Needs numpy and scipy.
#   python3 tools/open_world/heights.py /tmp/heights.bin && xvfb-run -a godot --path . --rendering-method mobile -s tools/open_world/ground.gd -- /tmp/heights.bin
# The second puts them into demo/open_world/ground and moves everything in the cells up or down with its ground. Then the three that always
# follow a change to the cells: far_meshes.gd, join_cells.gd, shadow_meshes.gd.
# Grid of 2 m, x and z from -512 to 768: the world itself is 0 to 256, and -128 to 0 north of the town for the castle hill.
# Erosion adapted from dandrino/terrain-erosion-3-ways (MIT), see THIRD_PARTY.md
import sys
import numpy as np
from scipy.ndimage import distance_transform_edt, map_coordinates, gaussian_filter, gaussian_filter1d
from scipy.sparse import coo_matrix
from scipy.sparse.linalg import spsolve
from scipy.spatial import cKDTree

N, S, O = 641, 2.0, -512.0
ax = np.arange(N) * S + O
X, Z = np.meshgrid(ax, ax)          # [z, x]
MARKET, CASTLE, CLIFF, FOOT = 1.2, 40.0, 26.0, 9.0         # CLIFF and FOOT: the lift's two ends, OpenWorld.CliffTop and CliffFoot
rng = np.random.default_rng(7)

def ss(v, a, b): t = np.clip((v - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def noise(wave, p=-2.2):
    f = np.fft.fftfreq(N, S); r = np.hypot(*np.meshgrid(f, f)); r[0, 0] = 1
    e = r ** p * (r > 1 / (wave * 4)) * np.exp(-(r * wave / 6) ** 2); e[0, 0] = 0
    n = np.fft.ifft2(np.fft.fft2(rng.standard_normal((N, N))) * e).real
    return n / n.std()
def hill(x, z, r0, r1, h): return h * (1 - ss(np.hypot(X - x, Z - z), r0, r1))
def box(x0, x1, z0, z1):            # metres outside a box, less than nothing in it
    dx, dz = np.maximum(x0 - X, X - x1), np.maximum(z0 - Z, Z - z1)
    return np.where((dx < 0) & (dz < 0), np.maximum(dx, dz), np.hypot(np.maximum(dx, 0), np.maximum(dz, 0)))

# Straight between x 128 and 152 through the world, in bends beyond it
river = np.abs(X - 140 - np.where(Z < 0, -44 * np.sin(Z / 80.), np.where(Z > 256, -46 * np.sin((Z - 256) / 95.), 0))) - 12

def erode(h, mask, steps):
    w, s, v = np.zeros_like(h), np.zeros_like(h), np.zeros_like(h)      # water, what it carries, how fast
    def drift(a, gx, gz):
        r = np.zeros_like(a)
        for dx in (-1, 0, 1):
            fx = np.maximum({-1: -gx, 0: 1 - abs(gx), 1: gx}[dx], 0)
            for dz in (-1, 0, 1): r += np.roll(fx * np.maximum({-1: -gz, 0: 1 - abs(gz), 1: gz}[dz], 0) * a, (dz, dx), (0, 1))
        return r
    J, I = np.mgrid[0:N, 0:N].astype(float)
    for _ in range(steps):
        w += rng.random(h.shape) * .0032
        gx, gz = np.roll(h, 1, 1) - np.roll(h, -1, 1), np.roll(h, 1, 0) - np.roll(h, -1, 0)
        m = np.hypot(gx, gz) + 1e-9; gx, gz = gx / m, gz / m
        d = h - map_coordinates(h, [J + gz, I + gx], order=1, mode='nearest')
        cap = np.maximum(d, .05) / S * v * w * 50
        dep = np.where(d < 0, np.minimum(-d, s), np.where(s > cap, .02 * (s - cap), .25 * (s - cap)))
        dep = np.clip(dep, -np.maximum(d, 0) * .5, .5)
        s = drift(s - dep, gx, gz); h = h + dep * mask; w = drift(w, gx, gz) * .99; v = 30 * np.maximum(d, 0) / S
    return h

# ---------- roads: where they go and how high they are there. Half as wide as `wide`. Nothing steeper than about 1 in 5.5 ----------
RAMP = [(204, 4, 15), (224, 4, 15.3), (224, 10, 15.6), (224, 68, 26.3), (224, 80, 26.6)]         # up onto the cliff from behind
ROADS = [
    (5.0, [(96, 240, 2.8), (96, 224, 2.8), (96, 212, 2.7), (96, 200, 2.6), (96, 164, 2.6), (96, 160, 2.6), (96, 148, 2.6), (96, 140, 2.4), (96, 122, 1.9), (96, 112, 1.2), (96, 77, 1.2), (96, 66, 2.6), (96, 48, 5.9), (96, 30, 9.2), (96, 10, 12.8)]),
    (4.8, [(20, 96, 8.4), (28, 96, 7.6), (36, 96, 6.2), (64, 96, 1.2), (115, 96, 1.2), (126, 96, .05), (128, 96, 0)]),
    (4.0, [(28, 98, 7.6), (28, 134, 11.5), (28, 165, 14.5), (28, 196, 13), (28, 226, 9.5)]),
    (4.8, [(28, 226, 9.5), (62, 222, 6.5), (98, 222.6, 2.8)]),
    (4.8, [(98, 224, 2.8), (122, 224, .1), (128, 224, 0), (152, 224, 0), (160, 224, .1), (202, 224, 6.4), (224, 224, 7)]),
    (4.8, [(152, 96, 0), (158, 96, .1), (202, 96, 7.4)]),
    (4.5, [(202, 153, FOOT), (202, 140, FOOT), (202, 96, 7.4), (202, 60, 10.4), (202, 6, 15)]),
    (4.5, RAMP),
    (4.5, [(202, 153, FOOT), (202, 168, FOOT), (202, 190, 7.6), (202, 224, 6.4)]),
    (4.5, [(96, 12, 12.6), (64, 9, 16), (48, -3.5, 18.3), (34, -8, 20.3), (22, -42, 25.2), (36, -74, 30), (52, -93, 33.3), (80, -96, 37.4), (92, -82, 40), (92, -74, 40)]),        # up to the castle
]
# ---------- level places: x, z, half of each side, how high (None: as it is there), over how many metres it gives way ----------
def P(x, z, hx, hz, y=None, over=4.5): return (x, z, hx, hz, y, over)
PLACES = [
    P(88.5, 94.5, 25.5, 18.5, MARKET, 9), P(107.5, 189, 11.5, 27, 2.6, 7), P(101, 155, 6, 7.5, 2.6, 5),          # market, workshop, wagon yard
    P(82, 28, 8, 9), P(108, 18, 6, 6), P(109, 34, 6, 6), P(108, 50, 6, 6), P(84, 52, 6, 6), P(72, 45, 6, 6), P(118, 58, 6, 6), P(106, 70, 6, 6), P(119, 75, 6, 6), P(121, 88, 6, 5), P(86, 71, 5, 5),
    P(80, 121, 6, 6), P(117, 117, 6, 6), P(82, 138, 8, 8, 2.3), P(112, 136, 8, 8, 2.3), P(82, 156, 6, 6), P(80, 172, 6, 6), P(110, 172, 6, 6, 2.6),
    P(40, 78, 7, 6), P(16, 82, 6, 6), P(42, 108, 6, 6.6), P(54, 108, 6, 6.6), P(42, 121.5, 6, 6.6), P(54, 121.5, 6, 6.6), P(14, 180, 6, 6), P(56, 185, 9, 7),
    P(44, 214, 7, 7), P(18, 238, 7, 7), P(222, 232, 12, 7, 7), P(214, 214, 3, 3), P(242, 235.5, 7, 6, 7), P(204.5, 150, 3.4, 4, FOOT, 3),
    P(236, 96, 6, 6), P(246, 112, 6, 6), P(210, 110, 2, 2), P(236, 90, 3, 3), P(246, 150, 7, 7), P(212.5, 150, 2.5, 4, CLIFF, .9),
    P(92, -52, 24, 24, CASTLE, 6), P(27.5, 34, 1.5, 1.5, None, 3), P(49, 42, 1.5, 1.5, None, 3), P(14, 12, 1.5, 1.5, None, 3), P(50, 14, 2, 2, None, 4),
    P(30.5, 223.5, 4, 4, 9.5, 5), P(199.5, 93.5, 4, 4, 7.3, 5),          # where the roads turn on a hillside: the wagon needs the inside of the bend
]

def along(path):
    p = np.array(path, float); d = np.hypot(*np.diff(p[:, :2], axis=0).T); at = np.concatenate([[0], np.cumsum(d)])
    t = np.arange(0, at[-1] + .25, .5); pts = np.stack([np.interp(t, at, p[:, i]) for i in range(3)], -1)
    pts[:, 2] = gaussian_filter1d(pts[:, 2], 6, mode='nearest')         # no kinks
    return pts
def lay(h, lines, inner, outer):    # all roads at once, so that none cuts into another where they meet
    pts = np.concatenate([along(p) for _, p in lines]); wide = np.concatenate([np.full(len(along(p)), w / 2) for w, p in lines])
    d, i = cKDTree(pts[:, :2]).query(np.stack([X, Z], -1), k=12)
    t = np.exp(-(d - d[..., :1]) / 1.5); y = (pts[i, 2] * t).sum(-1) / t.sum(-1)
    t = 1 - ss(d[..., 0] - wide[i[..., 0]], inner, outer); t = np.where(river < -.5, 0, t)
    return h * (1 - t) + y * t, d[..., 0] - wide[i[..., 0]]

# The land hangs between what its height is settled by: the roads, the squares, the river and the country round about
def hang(h, held):
    free = ~held; n = free.sum(); at = np.full(h.shape, -1); at[free] = np.arange(n); J, I = np.nonzero(free)
    b, rows, cols = np.zeros(n), [np.arange(n)], [np.arange(n)]; vals = [np.full(n, 4.)]
    for dj, di in ((0, 1), (0, -1), (1, 0), (-1, 0)):
        k = at[J + dj, I + di]; b += np.where(k < 0, h[J + dj, I + di], 0); inner = k >= 0
        rows.append(np.arange(n)[inner]); cols.append(k[inner]); vals.append(np.full(inner.sum(), -1.))
    h = h.copy(); h[free] = spsolve(coo_matrix((np.concatenate(vals), (np.concatenate(rows), np.concatenate(cols)))).tocsr(), b); return h

def land():
    big, mid, far = noise(160), noise(60), noise(420)
    h = 20 * ss(-X, -70, 60) + 14 * ss(-Z, -84, -6) * ss(-X, -128, -112) + 8 * ss(Z, 122, 215) * ss(-X, -128, -105)
    h += hill(18, 24, 4, 52, 8) + 12 * ss(X, 160, 204)
    R = np.hypot(X - 128, Z - 128); wild = ss(river, 2, 40)
    h = np.maximum(h + wild * np.maximum(big * 3.6 + mid * 1.1, -.35 * h - 1), 0)
    h += ss(R, 250, 560) * 190 * np.clip(1 - np.abs(far) / 2.2, .12, 1) ** 1.6 * ss(river, 10, 150) + ss(R, 300, 600) * 6 * big * ss(river, 10, 60)
    h = np.where(river < 1.9, 0, h * ss(river, 1, 26))
    # Inside: between the roads, with some life of its own away from them
    held = (box(-24, 290, -24, 280) > 0) | (box(10, 40, 10, 42) < 0) | (river < 1.9)
    lined, road = lay(h, [q for q in ROADS if q[1] != RAMP], 1, 1.5); held |= road < 1; h = np.where(road < 1, lined, h)
    for x, z, hx, hz, y, over in PLACES:
        if y is not None and y < 20: q = box(x - hx, x + hx, z - hz, z + hz) < 0; h = np.where(q, y, h); held |= q
    held[:1] = held[-1:] = held[:, :1] = held[:, -1:] = True
    h = hang(h, held); off = distance_transform_edt(~held) * S
    h = np.maximum(h + ss(off, 3, 24) * (1.6 * big + 1.3 * mid) * ss(river, 4, 20), .0 + .25 * ss(river, 2, 8))
    # The cliff in the east
    edge = 211 + 2 * np.sin(Z / 17.) + .8 * mid
    c = ss(X, edge - 2.5, edge + 2.5) * ss(Z, 60, 68) * (1 - ss(Z, 187, 193))
    h = h * (1 - c) + c * (CLIFF + 9 * ss(X, 222, 290) + 1.3 * big * ss(X, 214, 236))
    # The castle hill, in ledges
    r = np.hypot(X - 92, (Z + 52) * .95); r = r + 9 * noise(38) * ss(r, 26, 40)
    q = 3 * (1 - ss(r, 31, 78)); u = .12 * q / 3 + .88 * (np.floor(q) + ss(q - np.floor(q), .58, .95)) / 3
    h = (h + np.maximum(CASTLE - h, 0) * u) * ss(river, 0, 16)
    h = np.where(river < 0, -3 * ss(-river, 0, 7), h); h = np.where((river >= 0) & (river < 1.9), np.minimum(h, .1), h)
    near = 1 - ss(np.hypot(X - 92, Z + 52), 70, 95)
    return erode(h, ss(river, 6, 20) * (1 - .9 * c) * (1 - .92 * near) * np.where(R < 190, .3, 1.), 90)

def main(to):
    h = land()
    h, _ = lay(h, ROADS, 1, 9)
    for x, z, hx, hz, y, over in PLACES:
        d = box(x - hx, x + hx, z - hz, z + hz); t = 1 - ss(d, 1, over + 1)
        if y is None: y = h[int(round((z - O) / S)), int(round((x - O) / S))]
        h = h * (1 - t) + y * t
    h, road = lay(h, ROADS, .6, 4)
    for x, z, hx, hz, y, over in PLACES:
        if y in (MARKET, FOOT, CLIFF, CASTLE): t = 1 - ss(box(x - hx, x + hx, z - hz, z + hz), 0, 1.9); h = h * (1 - t) + y * t
    # The docks and both ends of the bridge at the water's edge
    for z, hz in ((96, 6), (224, 4)):
        t = (1 - ss(box(125, 155, z - hz, z + hz), 0, 3)) * (river >= 0); h = h * (1 - t) + np.minimum(h, 0) * t
    # How much of each picture, as metres to the edge of it: that stays sharp on so wide a grid
    _, street = lay(h * 0, [(6.5, [(96, 80, 0), (96, 10, 0)])], 0, 1)
    square = np.minimum(box(64, 113, 77, 112), box(64, 96, 77, 112))
    paved = np.clip(.5 - np.minimum(square, street) / 6, 0, 1); earth = np.clip(.5 - np.where(river > .5, road, 9) / 6, 0, 1)
    np.stack([h, earth, paved], -1).astype('<f4').tofile(to)
    a, b, c = (int((v - O) / S) for v in (0, 256, -128))
    g, l = h[a:b + 1, a:b + 1], river[a:b + 1, a:b + 1] > 1
    slope = np.degrees(np.arctan(np.hypot(*np.gradient(h, S)))); s = slope[a:b + 1, a:b + 1][l]; v = g[l]
    print('%.1f to %.1f m, 90%% within %.1f m, level %.0f%%, over 42 degrees %.1f%%' % (v.min(), v.max(), np.percentile(v, 95) - np.percentile(v, 5), (s < 2).mean() * 100, (s > 42).mean() * 100))
    for w, p in ROADS:
        q = along(p); y = map_coordinates(h, [(q[:, 1] - O) / S, (q[:, 0] - O) / S], order=1)
        on = np.abs(q[:, 0] - 140) > 15; rise = np.degrees(np.arctan(np.abs(y[6:] - y[:-6]) / 3))[on[6:]]
        side = np.degrees(np.arctan(np.abs(np.diff([map_coordinates(h, [(q[:, 1] + k * n[1] - O) / S, (q[:, 0] + k * n[0] - O) / S], order=1) for k in (-1.5, 1.5) for n in [(0, 1) if abs(p[0][0] - p[1][0]) > abs(p[0][1] - p[1][1]) else (1, 0)]], axis=0)) / 3))[0][on]
        print('   road from %s to %s: at most %.1f degrees up, %.1f to the side' % (p[0][:2], p[-1][:2], rise.max(), np.percentile(side, 97)))

main(sys.argv[1])
