#!/usr/bin/env python3
# Light trees, bushes, ferns and rocks with pixel textures, made from Quaternius' Stylized Nature MegaKit (CC0):
#   python3 tools/forest/build_forest.py <folder of the kit's glTF> /tmp/forest
#   godot --path . -s tools/forest/pack_forest.gd -- /tmp/forest      (on a screen or under xvfb: headless leaves the grass empty)
# Trunks and rocks are simplified. Leaves are made again as few crossed cards where the kit has hundreds of small ones.
# Needs numpy, scipy, pillow, fast_simplification.
import json, sys, os
import numpy as np
from PIL import Image
from scipy.cluster.vq import kmeans2
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components, dijkstra
import fast_simplification

KIT, OUT = sys.argv[1], sys.argv[2]
TEX = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../demo/open_world/forest')
os.makedirs(OUT, exist_ok=True); os.makedirs(TEX, exist_ok=True)
rng = np.random.default_rng(11)

# ---------- pixel textures: 24 colours in all ----------
hexes = '141a12 1e2a18 2a3a1e 38502a 4c6632 66803e 8a9a50 b0b46a 2e241c 42342a 5a483a 75604c 92806a b0a08a 3a3c3e 54585a 72767a 969a9a c0c0b8 e8e4dc 223026 32483a 7a4a2a a8743c'
PALETTE = np.array([[int(h[i:i+2], 16) for i in (0, 2, 4)] for h in hexes.split()], float)
def snap(rgb, pick):
    p = PALETTE[pick]
    return p[((rgb[..., None, :] - p) ** 2).sum(-1).argmin(-1)].astype(np.uint8)

def bark_or_rock(name, size, pick, low, high, out):
    im = np.asarray(Image.open(f'{KIT}/{name}').convert('L').resize((size, size), Image.BOX), float)
    a, b = np.percentile(im, (2, 98)); t = np.clip((im - a) / (b - a), 0, 1)[..., None]
    Image.fromarray(snap(np.array(low) * (1 - t) + np.array(high) * t, pick)).save(f'{TEX}/{out}')
bark_or_rock('Bark_NormalTree.png', 32, slice(8, 14), (46, 36, 28), (146, 128, 106), 'bark.png')
bark_or_rock('Rocks_Diffuse.png', 32, slice(14, 19), (58, 60, 62), (150, 154, 154), 'stone.png')

# Cards to draw leaves on, 32 pixels across, each pixel 4 to 8 cm in the world. By hand as it were: every leaf is one of a few stamps
ATLAS = np.zeros((128, 192, 4), np.uint8)          # cells of 64: broad leaves, far leaves, pine | fern, flowers, bush
paint = np.random.default_rng(4)
STAMPS = [[' l', 'lm', 'md'], ['lm ', 'mmd'], ['ll', 'md'], [' lm', 'mmd', 'd  '], ['l ', 'mm', ' d']]
def put(cell, x, y, colour):
    h, w = cell.shape[:2]
    if 0 < x < w - 1 and 0 < y < h - 1: cell[y, x] = (*PALETTE[colour], 255)
def stamp(cell, x, y, shade):       # l lit, m middle, d in its own shade
    for dy, row in enumerate(STAMPS[paint.integers(len(STAMPS))]):
        for dx, what in enumerate(row):
            if what != ' ': put(cell, x + dx, y + dy, max(0, shade + {'l': 1, 'm': 0, 'd': -1}[what]))
def leaves(size, count, round_, darkest, lightest):     # dark ones at the back and below, lit ones in front and on top
    cell = np.zeros((size, size, 4), np.uint8); half = size / 2
    for i in range(count):
        r, a = round_ * np.sqrt(paint.random()), paint.random() * 6.283; x, y = half - 1 + r * np.cos(a), half - 1 + r * np.sin(a)
        light = 0.5 * i / count + 0.5 * (1 - y / size) + paint.uniform(-0.15, 0.15)
        stamp(cell, int(x), int(y), int(np.clip(round(darkest + light * (lightest - darkest)), 1, 6)))
    return cell
def sheet(x0, y0, cell):
    k = 64 // cell.shape[0]; ATLAS[y0:y0 + 64, x0:x0 + 64] = cell.repeat(k, 0).repeat(k, 1)
sheet(0, 0, leaves(32, 165, 13.5, 1, 5))
sheet(64, 0, leaves(64, 700, 28, 1, 4))         # bigger cards far off, so as many pixels to the metre
sheet(128, 64, leaves(32, 150, 13.5, 2, 6))
def needles():              # drooping boughs to both sides, lit along the top, with needles hanging from them
    cell = np.zeros((32, 32, 4), np.uint8)
    for y in range(3, 27, 3):
        for way in (-1, 1):
            start, slope = y + int(paint.integers(-1, 2)), paint.uniform(0.15, 0.6)
            for t in range(int(paint.integers(6, 15))):
                for d in range(int(paint.integers(1, 5))): put(cell, 16 + way * t, start + int(t * slope) + d, [3, 2, 1, 20][d])
    return cell
sheet(128, 0, needles())
def fern():                 # a stem with leaflets, shorter toward the tip
    cell = np.zeros((32, 32, 4), np.uint8)
    for y in range(2, 31):
        put(cell, 15, y, 3); put(cell, 16, y, 2)
        if y % 3 == 2: continue
        wide = int(min((y - 1) * 0.9, 13 - max(0, y - 22)))
        for d in range(1, wide + 1): put(cell, 15 - d, y - d // 4, 4 if y % 3 else 3); put(cell, 16 + d, y - d // 4, 3 if y % 3 else 2)
    return cell
sheet(0, 64, fern())
def flowers():
    cell = np.zeros((32, 32, 4), np.uint8)
    for i in range(5):
        x, top = 4 + i * 6 + int(paint.integers(-1, 2)), 4 + int(paint.integers(0, 7))
        for y in range(top, 31): put(cell, x, y, 4)
        for k, y in enumerate(range(top, top + 12, 2)): put(cell, x, y, 19); put(cell, x + (1 if k % 2 else -1), y + 1, 18); put(cell, x + (-1 if k % 2 else 1), y, 19 if k > 1 else 18)
        put(cell, x - 1, 28, 3); put(cell, x + 1, 27, 4)
    return cell
sheet(64, 64, flowers())
def clear(image, colour):       # a colour under the clear pixels, or what is far off gets dark rims
    image[image[..., 3] == 0, :3] = PALETTE[colour]; return Image.fromarray(image)
clear(ATLAS, 2).save(f'{TEX}/leaves.png')
# Four tufts of grass, 16 pixels each: blades a pixel broad, two at the foot
TUFTS = np.zeros((16, 64, 4), np.uint8)
for k in range(4):
    cell = np.zeros((16, 16, 4), np.uint8)
    for i in range(9 if k < 3 else 6):
        x, high, lean = 2 + i * 12 / (8 if k < 3 else 5), int(paint.integers(6, 15)), paint.uniform(-0.28, 0.28)
        for t in range(high):
            at = int(round(x + lean * t * t / high * 1.6)); c = [1, 2, 3, 4, 5][min(4, int(t / high * 4 + i % 2))]
            if 0 <= at < 16: cell[15 - t, at] = (*PALETTE[c], 255)
            if t < high * 0.45 and 0 <= at + 1 < 16: cell[15 - t, at + 1] = (*PALETTE[max(1, c - 1)], 255)
        if k == 3 and 0 <= at < 16: cell[15 - high + 1:15 - high + 3, at] = (*PALETTE[7], 255)       # gone to seed
    TUFTS[:, k * 16:k * 16 + 16] = cell
clear(TUFTS, 2).save(f'{TEX}/tufts.png')
rng.bit_generator.advance(2496)         # where the numbers stood when the trees and the clearing were settled
CELL = {k: (x / 192, y / 128, 64 / 192, 64 / 128) for k, (x, y) in dict(leaf=(0, 0), far=(64, 0), pine=(128, 0), fern=(0, 64), flower=(64, 64), bush=(128, 64)).items()}

# ---------- models ----------
def read(name):
    g = json.load(open(f'{KIT}/{name}.gltf')); b = open(f'{KIT}/{name}.bin', 'rb').read(); out = {}
    def acc(i):
        a = g['accessors'][i]; v = g['bufferViews'][a['bufferView']]
        t = {5126: 'f4', 5123: 'u2', 5125: 'u4'}[a['componentType']]; k = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3}[a['type']]
        return np.frombuffer(b, t, a['count'] * k, v.get('byteOffset', 0) + a.get('byteOffset', 0)).reshape(-1, k)
    for p in g['meshes'][0]['primitives']:
        out[g['materials'][p['material']]['name'].split('_')[0]] = (acc(p['attributes']['POSITION']).astype(float), acc(p['indices']).reshape(-1, 3).astype(int))
    return out

class Surface:
    def __init__(s): s.v, s.n, s.uv, s.c, s.lods, s.count = [], [], [], [], [], 0
    def add(s, v, n, uv, c, f):
        s.v.append(v); s.n.append(n); s.uv.append(uv); s.c.append(c); f = np.asarray(f) + s.count; s.count += len(v); return f
    def level(s, faces): s.lods.append(np.concatenate(faces) if len(faces) else np.zeros((1, 3), int))
    def data(s): return dict(v=np.concatenate(s.v).round(3).ravel().tolist(), n=np.concatenate(s.n).round(3).ravel().tolist(), uv=np.concatenate(s.uv).round(4).ravel().tolist(), c=np.concatenate(s.c).round(3).ravel().tolist(), lods=[l.ravel().tolist() for l in s.lods])

def weld(v, f):
    u, inv = np.unique(v.round(4), axis=0, return_inverse=True); f = inv.reshape(-1)[f]
    return u, f[(f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 0] != f[:, 2])]

# Simplified as far as that goes, and the rest by welding what is close together, as little as will do
def fewer(v, f, target):
    for agg in (3, 7, 10):
        if len(f) > target: v, f = fast_simplification.simplify(v.astype('f4'), f.astype('i4'), 1 - target / len(f), agg=agg); v, f = weld(v.astype(float), f)
    grid, was = 0.06, (v, f)
    while len(f) > target * 1.1 and grid < 3:
        group = np.unique(np.floor(was[0] / (grid, grid * 2.5, grid) + 0.5), axis=0, return_inverse=True)[1].reshape(-1)
        v = np.stack([np.bincount(group, was[0][:, i]) / np.bincount(group) for i in range(3)], 1); f = group[was[1]]
        f = f[(f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 0] != f[:, 2])]; f = f[np.unique(np.sort(f, 1), axis=0, return_index=True)[1]]; grid *= 1.12
    return v, f

def solid_level(surface, v, f, target, tile, sway, flat=False):
    v, f = weld(v, f)
    v, f = fewer(v, f, target)
    fn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]]); keep = np.linalg.norm(fn, axis=1) > 1e-7; f, fn = f[keep], fn[keep]
    vn = np.zeros_like(v); [np.add.at(vn, f[:, i], fn) for i in range(3)]; vn /= np.linalg.norm(vn, axis=1)[:, None] + 1e-9; fn = fn / np.linalg.norm(fn, axis=1)[:, None]
    ax = np.abs(fn).argmax(1); made, vs, ns, uvs, faces = {}, [], [], [], []
    for fi, tri in enumerate(f):
        ids = []
        for i in tri:
            key = (i, ax[fi], fi if flat else -1)
            if key not in made:
                made[key] = len(vs); p = v[i]; vs.append(p); ns.append(fn[fi] if flat else vn[i])
                uvs.append(((p[2] if ax[fi] == 0 else p[0]) / tile, (p[2] if ax[fi] == 1 else -p[1]) / tile))
            ids.append(made[key])
        faces.append(ids[::-1])         # glTF winds the other way from Godot
    vs, ns = np.array(vs), np.array(ns)
    c = np.ones((len(vs), 3)); c[:, 0] = np.clip(0.55 + vs[:, 1] * 0.5, 0.55, 1); c[:, 1] = sway(vs); c[:, 2] = 0.5
    surface.level([surface.add(vs, ns, np.array(uvs), c, faces)])

# A trunk or branch made again as a plain tube through the middle of the kit's own
def tubes(surface, v, f, plan, sway, slim):
    v, f = weld(v, f); e = np.r_[f[:, :2], f[:, 1:], f[:, ::2]]; n = len(v)
    web = coo_matrix((np.linalg.norm(v[e[:, 0]] - v[e[:, 1]], axis=1) + 1e-6, (e[:, 0], e[:, 1])), (n, n)).tocsr()
    label = connected_components(web, False)[1]; limbs = []
    for k in range(label.max() + 1):
        mine = np.flatnonzero(label == k); p = v[mine]; near = p[:, 1] < p[:, 1].min() + 0.15 if k == label[v[:, 1].argmin()] else None
        if near is None:        # a branch starts where it is thickest: the end closer to the trunk's middle
            far = mine[dijkstra(web, False, mine[0])[mine].argmax()]; other = mine[dijkstra(web, False, far)[mine].argmax()]
            first = min((far, other), key=lambda i: np.hypot(v[i, 0], v[i, 2]) + 0.15 * v[i, 1]); start = [first]
        else: start = mine[near]
        way = dijkstra(web, False, start, min_only=True)[mine]; limbs.append((way.max(), p, way, near is not None))
    limbs.sort(key=lambda l: (-l[3], -l[0])); levels = []
    for most, trunk, branch in plan:
        faces = []
        for length, p, way, main in limbs[:most]:
            sides, rings = trunk if main else branch; cut = np.linspace(0, length, rings + 1); middle, wide = [], []
            for at in cut:
                band = p[np.abs(way - at) <= max(length / rings * 0.3, np.sort(np.abs(way - at))[min(7, len(p) - 1)])]; c = band.mean(0); middle.append(c); wide.append(np.median(np.linalg.norm(band - c, axis=1)))
            middle, wide = np.array(middle), np.array(wide) * slim; wide[-1] *= 0.3
            if main: middle[0, 1] = -0.15; wide[0] *= 1.25
            vs, ns, uvs = [], [], []; side = np.array([1.0, 0, 0]); run = np.r_[0, np.cumsum(np.linalg.norm(np.diff(middle, axis=0), axis=1))]; around = max(1, round(6.283 * wide[:2].mean() / 0.8))
            for i in range(rings + 1):
                axis = middle[min(i + 1, rings)] - middle[max(i - 1, 0)]; axis /= np.linalg.norm(axis) + 1e-9; side = side - axis * side.dot(axis); side /= np.linalg.norm(side) + 1e-9; other = np.cross(axis, side)
                for s_ in range(sides + 1): a = s_ / sides * 6.283; d = side * np.cos(a) + other * np.sin(a); vs.append(middle[i] + d * wide[i]); ns.append(d); uvs.append((s_ / sides * around, -run[i] * 0.8))
            vs = np.array(vs); c = np.ones((len(vs), 3)); c[:, 0] = np.clip(0.5 + vs[:, 1] * 0.25, 0.5, 1); c[:, 1] = sway(vs); c[:, 2] = 0.5
            tri = [t for r in range(rings) for q in range(sides) for a, b in [(r * (sides + 1) + q, (r + 1) * (sides + 1) + q)] for t in ((a, b, a + 1), (a + 1, b, b + 1))]
            faces.append(surface.add(vs, np.array(ns), np.array(uvs), c, tri))
        surface.level(faces)
    top = [p[way.argmax()] for _, p, way, _ in limbs]; return np.array(top)

def card(surface, at, right, up, cell, normal_of, ao, sway, tint):
    x, y, w, h = CELL[cell]; v = np.array([at - right + up, at + right + up, at + right - up, at - right - up])
    uv = np.array([(x, y), (x + w, y), (x + w, y + h), (x, y + h)]); c = np.tile([ao, 0, tint], (4, 1)); c[:, 1] = sway(v)
    return surface.add(v, np.array([normal_of(p) for p in v]), uv, c, [(0, 1, 2), (0, 2, 3)])

def turned(a, b): return np.array([np.cos(a) * np.cos(b), np.sin(b), np.sin(a) * np.cos(b)])

def crown(surface, points, count, grow, cell, centre, reach, sway, least, most):
    where, label = kmeans2(points, count, minit='++', seed=3); faces = []
    for k in range(count):
        mine = points[label == k]
        if len(mine) == 0: continue
        at = mine.mean(0); size = np.clip(np.linalg.norm(mine - at, axis=1).mean() * grow, least, most)
        out = (at - centre) / reach; depth = np.clip(np.linalg.norm(out), 0, 1)
        ao = np.clip(0.3 + 0.55 * depth + 0.25 * out[1], 0.22, 1); tint = rng.random(); a = rng.random() * 3.14
        def normal_of(p): d = (p - centre) / reach + np.array([0, 0.25, 0]); return d / (np.linalg.norm(d) + 1e-6)
        for turn in (0, 1.57):
            right = turned(a + turn, rng.uniform(-0.5, 0.5)) * size; fwd = turned(a + turn + 1.57, 0); up = np.cross(right, fwd); up *= size / np.linalg.norm(up); up *= np.sign(up[1]) or 1
            faces.append(card(surface, at, right, up, cell, normal_of, ao, sway, tint))
    surface.level(faces)

def save(name, **surfaces):
    json.dump({k: s.data() for k, s in surfaces.items()}, open(f'{OUT}/{name}.json', 'w'))
    print(name, {k: [len(l) for l in s.lods] for k, s in surfaces.items()}, 'height %.1f' % max(np.concatenate(s.v)[:, 1].max() for s in surfaces.values()))

def spread(v, scale, wide, top):        # the crown broader than the kit's
    v = v * scale; t = np.clip(v[:, 1] / top, 0, 1); k = 1 + (wide - 1) * t * t * (3 - 2 * t); v[:, 0] *= k; v[:, 2] *= k; return v

# (limbs, (sides, rings) of the trunk, of a branch) for each level
BARK = [(11, (7, 7), (4, 4)), (6, (5, 4), (3, 2)), (1, (3, 2), (3, 1))]
def tree(name, kit, scale, wide, cards, slim):
    parts = read(kit); top = parts['Bark'][0][:, 1].max() * scale
    def sway(v): return np.clip((v[:, 1] - 2) / (top * 1.1), 0, 1) ** 1.6
    wood, green = Surface(), Surface(); tv, tf = parts['Bark']
    tubes(wood, spread(tv, scale, wide, top), tf, BARK, sway, slim)
    lv, lf = parts.get('Leaves', parts.get('Leaf')); lv = spread(lv, scale, wide, top); mid = lv[lf].mean(1)
    centre = (mid.min(0) + mid.max(0)) / 2; reach = (mid.max(0) - mid.min(0)) / 2 + 0.3
    for n, grow, least, most, c in cards: crown(green, mid, n, grow, c, centre, reach, sway, least, most)
    save(name, bark=wood, leaves=green)

NEAR = [(125, 1.45, 0.6, 1.25, 'leaf'), (42, 1.5, 1.0, 2.0, 'far'), (10, 1.35, 1.7, 3.0, 'far')]
tree('tree_tall', 'CommonTree_4', 1.75, 2.0, NEAR, 0.58)
tree('tree_broad', 'CommonTree_3', 1.7, 1.9, [(150, 1.45, 0.6, 1.25, 'leaf'), (50, 1.5, 1.0, 2.0, 'far'), (11, 1.35, 1.7, 3.0, 'far')], 0.6)
tree('tree_low', 'CommonTree_5', 1.5, 1.7, NEAR, 0.6)
tree('tree_pine', 'Pine_4', 1.7, 0.85, [(110, 1.25, 0.7, 1.35, 'pine'), (38, 1.35, 1.1, 2.0, 'pine'), (10, 1.2, 1.6, 2.8, 'pine')], 0.6)

def bush(name, wide, high):
    green = Surface(); lv, lf = read('Bush_Common')['Leaves']; mid = lv[lf].mean(1) * (wide, high, wide)
    def sway(v): return np.clip(v[:, 1] / 6, 0, 0.25)
    for n, grow, c in ((16, 1.5, 'bush'), (6, 1.5, 'bush')): crown(green, mid, n, grow, c, np.array([0, high * 0.3, 0]), np.array([wide, high, wide]), sway, 0.4, 1.1)
    save(name, leaves=green)
bush('bush_a', 1.25, 1.1); bush('bush_b', 1.9, 1.7)

def fern():
    green = Surface(); faces = []
    def sway(v): return np.clip(v[:, 1] / 5, 0, 0.2)
    for i in range(7):
        a = i / 7 * 6.283 + rng.uniform(-0.2, 0.2); out, side = turned(a, 0), turned(a + 1.57, 0); ln = rng.uniform(0.75, 1.0); x, y, w, h = CELL['fern']
        spine = [np.array([0, 0.02, 0]), out * ln * 0.45 + [0, 0.5 * ln, 0], out * ln + [0, 0.42 * ln, 0]]
        v, uv = [], []
        for k, p in enumerate(spine): v += [p - side * 0.3, p + side * 0.3]; uv += [(x, y + h * (1 - k / 2)), (x + w, y + h * (1 - k / 2))]
        v = np.array(v); c = np.tile([0.0, 0, rng.random()], (6, 1)); c[:, 0] = [0.35, 0.35, 0.8, 0.8, 1, 1]; c[:, 1] = sway(v)
        faces.append(green.add(v, np.tile([0, 1, 0], (6, 1)).astype(float), np.array(uv), c, [(0, 1, 2), (1, 3, 2), (2, 3, 4), (3, 5, 4)]))
    green.level(faces); save('fern', leaves=green)
fern()
def flowers():
    green = Surface(); faces = []
    for a in (0.3, 1.4, 2.5): faces.append(card(green, np.array([0, 0.35, 0]), turned(a, 0) * 0.36, np.array([0, 0.36, 0]), 'flower', lambda p: np.array([0, 1.0, 0]), 0.95, lambda v: np.clip(v[:, 1] / 5, 0, 0.2), 0.5))
    green.level(faces); save('flowers', leaves=green)
flowers()
for i, (scale, squash) in enumerate((((1.0), 0.75), ((1.15), 0.6), ((0.9), 0.85))):
    stone = Surface(); v, f = read(f'Rock_Medium_{i + 1}')['Rocks']
    for n in (110, 36): solid_level(stone, v * np.array([scale, scale * squash, scale]), f, n, 1.3, lambda v: np.zeros(len(v)), True)
    save(f'boulder_{"abc"[i]}', stone=stone)

# ---------- a lookout: a dead trunk with holds, and boards across to the tree behind it ----------
HIGH, FRONT = 5.6, 0.48
def lookout():
    wood = Surface(); sides, rows = 10, 9; v, uv = [], []
    for r in range(rows + 1):
        y = HIGH * r / rows - 0.06; size = 1.0 + 0.28 * max(0, 1 - y / 0.9) ** 2
        for s in range(sides + 1):
            a = s / sides * 6.283; c, d = np.cos(a), np.sin(a); k = (abs(c) ** 4 + abs(d) ** 4) ** -0.25
            bump = 1 if d > 0.3 else 1 + 0.06 * np.sin(s % sides * 2.4 + r * 1.7)
            v.append((c * k * 0.5 * size * bump, y, d * k * (FRONT if d > 0 else 0.46) * size * bump)); uv.append((s / sides * 3, -y))
    v = np.array(v); n = v * (1, 0, 1); n /= np.linalg.norm(n, axis=1)[:, None]; faces = []
    for r in range(rows):
        for s in range(sides): a, b = r * (sides + 1) + s, (r + 1) * (sides + 1) + s; faces += [(a, a + 1, b), (a + 1, b + 1, b)]
    c = np.ones((len(v), 3)); c[:, 0] = np.clip(0.5 + v[:, 1] * 0.25, 0.5, 0.72); c[:, 1] = 0
    kept = [wood.add(v, n, np.array(uv), c, faces)]; holds = []
    def knob(x, y, wide, high, out, pale):         # half a bracket: flat on top, a hand's depth out
        ring = [(-1, 0), (-0.6, 0.75), (0, 1), (0.6, 0.75), (1, 0)]
        top = [(x + a * wide, y, FRONT - 0.02 + b * out) for a, b in ring]; low = [(x + a * wide * 0.55, y - high, FRONT - 0.02 + b * out * 0.35) for a, b in ring]
        p = np.array(top + low); f = [(0, 2, 1), (0, 3, 2), (0, 4, 3)] + [t for i in range(4) for t in ((i, i + 1, i + 5), (i + 1, i + 6, i + 5))]
        q = p[np.array(f)].reshape(-1, 3); nn = np.cross(q[2::3] - q[0::3], q[1::3] - q[0::3]); nn = np.repeat(nn / np.linalg.norm(nn, axis=1)[:, None], 3, 0)
        col = np.tile([pale, 0, 0.5], (len(q), 1)); kept.append(wood.add(q, nn, q[:, :2] * 0.5 + 0.13, col, np.arange(len(q)).reshape(-1, 3)))
        holds.append((round(float(x), 3), round(float(y), 3)))
    y = 0.35
    for row in range(40):
        if y > HIGH - 0.2: break
        for side in (-1, 1): knob(side * rng.uniform(0.2, 0.3), y + rng.uniform(-0.05, 0.05), rng.uniform(0.07, 0.1), 0.07, rng.uniform(0.05, 0.08), rng.choice([0.9, 1.0, 1.0]))
        y += 0.3
    wood.level(kept); save('lookout', bark=wood); return holds
holds = lookout()

from layout import lay
things, ground = lay(rng)
Image.fromarray(ground).save(f'{TEX}/ground.png')
blades = []
for i in range(760): blades.append([round(float(t), 3) for t in (rng.uniform(-8, 8), rng.uniform(-8, 8), rng.random() * 6.283, rng.uniform(0.7, 1.25))])
json.dump(dict(things=things, holds=holds, high=HIGH, front=FRONT, grass=blades), open(f'{OUT}/layout.json', 'w'))
from collections import Counter
print(Counter(t['kind'] for t in things))
