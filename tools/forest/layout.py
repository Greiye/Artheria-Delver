# Where everything in the wood stands. Once: it is kept in the cell's scene, where it can be moved by hand
import numpy as np
def lay(rng):
    view, rocks = np.array([50., 14.]), np.array([27., 24.])        # where it is meant to be seen from, and looks past
    path = np.array([[66, 9], [56, 13], [47, 18], [38, 27], [33, 36], [34, 46], [41, 55], [45, 66]], float)
    fine = np.concatenate([path[i] + (path[i + 1] - path[i]) * np.linspace(0, 1, 30)[:, None] for i in range(len(path) - 1)])
    glade = np.array([34., 29.])
    things, taken = [], []
    def clear(p, r): return all(np.hypot(*(p - q)) > r + s for q, s in taken)
    def off(p): return np.hypot(*(fine - p).T).min()
    def put(kind, p, r, scale=1.0, yaw=None): taken.append((np.array(p, float), r)); things.append(dict(kind=kind, x=round(float(p[0]), 2), z=round(float(p[1]), 2), yaw=round(float(rng.random() * 6.283 if yaw is None else yaw), 3), scale=round(float(scale), 2)))
    # The frame of the picture, then the lookouts, then the wood round them
    for kind, x, z, s in (('tree_tall', 43, 29, 1.0), ('tree_tall', 41.5, 14.5, 1.05), ('tree_broad', 34, 21, 0.95), ('tree_tall', 29.5, 39.5, 1.0), ('tree_broad', 21, 30, 1.0), ('tree_broad', 37, 9, 1.0), ('tree_tall', 47.5, 31.5, 0.9)): put(kind, (x, z), 1.1, s)
    for x, z, to in ((27.5, 34, glade), (49, 42, (40, 34)), (14, 12, (24, 19))):        # the holds on the side one comes from, a live tree at its back
        way = np.array(to) - (x, z); way = way / np.hypot(*way)
        put('lookout', (x, z), 2.2, 1, np.arctan2(*way)); taken[-1] = (np.array([x, z]) - way, 2.2)
        put('tree_tall', np.array([x, z]) - way * 2.9, 1.1, 0.95)
    want = 42
    for _ in range(6000):
        if want == 0: break
        p = rng.uniform(2.5, 61.5, 2)
        if off(p) < 2.4 or np.hypot(*(p - glade)) < 8.5 or np.hypot(*(p - view)) < 5 or not clear(p, 1.9) or (p[0] < glade[0] and abs(p[1] - glade[1] - (glade[0] - p[0]) * 0.27) < 3.2): continue      # the last is the way the evening sun comes in
        pine = rng.random() < (0.55 if p[0] < 20 else 0.15)
        put('tree_pine' if pine else rng.choice(['tree_tall', 'tree_broad', 'tree_low'], p=[0.4, 0.35, 0.25]), p, 1.3, rng.uniform(0.82, 1.15)); want -= 1
    for x, z, k, s in ((39.5, 20.5, 'a', 1.1), (38.3, 21.9, 'c', 0.9), (40.9, 21.7, 'b', 0.8)): put('boulder_' + k, (x, z), 0.8, s)
    for kinds, many, room, least, sizes in ((['bush_a', 'bush_b'], 70, 0.9, 2.0, (0.75, 1.2)), (['fern'], 90, 0.5, 1.3, (0.8, 1.5)), (['boulder_a', 'boulder_b', 'boulder_c'], 14, 0.9, 1.8, (0.5, 1.3)), (['flowers'], 90, 0.25, 1.2, (0.7, 1.1))):
        for _ in range(4000):
            if many == 0: break
            p = rng.uniform(1.5, 62.5, 2)
            away = np.hypot(*(p - glade))
            if off(p) < least or not clear(p, room) or np.hypot(*(p - view)) < 3.5 or (kinds[0].startswith('bush') and away < 7.5) or (kinds[0] == 'flowers' and away > 14): continue
            put(rng.choice(kinds), p, room * 0.6, rng.uniform(*sizes)); many -= 1
    # The ground: r light, g path, b grass
    n = 128; zz, xx = (np.mgrid[:n, :n] + 0.5) * 64 / n; spot = np.stack([xx, zz], -1)
    way = np.min([np.hypot(*(spot - p).transpose(2, 0, 1)) for p in fine[::3]], 0)
    shade = np.zeros((n, n)); bare = np.zeros((n, n))
    for t in things:
        d = np.hypot(xx - t['x'], zz - t['z'])
        if t['kind'].startswith('tree'): shade += 0.55 * np.exp(-(d / (3.6 * t['scale'])) ** 2); bare = np.maximum(bare, 1 - np.clip(d - 0.5, 0, 1))
        elif t['kind'].startswith(('boulder', 'lookout')): bare = np.maximum(bare, 1 - np.clip(d - 0.6, 0, 1))
    lumps = sum(np.sin(xx * a + b) * np.sin(zz * c + d) for a, b, c, d in rng.uniform(0.15, 0.7, (5, 4)) * (1, 9, 1, 9)) / 5
    light = np.clip(1 - shade * 0.75, 0.15, 1); trod = np.clip(1.5 - way, 0, 1)
    grass = np.clip(0.35 + 0.65 * light + lumps * 0.35, 0.1, 1) * (1 - np.clip(1.9 - way, 0, 1)) * (1 - bare)
    edge = np.minimum(np.minimum(xx, zz), np.minimum(64 - xx, 64 - zz)); grass *= np.clip(edge / 5, 0, 1)
    return things, (np.stack([light, trod, grass], -1) * 255).astype(np.uint8)
