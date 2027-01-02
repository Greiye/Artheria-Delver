#!/usr/bin/env python3
"""Takes the triangles out of .glb models that nobody can see: inside another shape, or flat against one.

Many models are boxes pushed into each other, and every box is drawn whole. A triangle goes only if none of the
points on it has a free line out in any of 400 directions. Nodes are looked at one by one, since a part may move or
be taken off. Skinned models are left alone. What stays keeps its place, colours and normals.

Run last, after the tools that write models: python3 tools/cull_hidden.py <glb or folder>... [--dry]
Needs: pip install numpy trimesh embreex
"""
import json, struct, sys
from pathlib import Path
import numpy as np
import trimesh
from trimesh.ray.ray_pyembree import RayMeshIntersector

KINDS = {5120: 'i1', 5121: 'u1', 5122: '<i2', 5123: '<u2', 5125: '<u4', 5126: '<f4'}
WIDE = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}
i = np.arange(400) + 0.5
WAYS = np.stack([np.cos(i * 2.399963) * np.sqrt(1 - (1 - i / 200) ** 2), np.sin(i * 2.399963) * np.sqrt(1 - (1 - i / 200) ** 2), 1 - i / 200], 1)
POINTS = np.array([(a, b, 12 - a - b) for a in range(1, 12) for b in range(1, 12 - a) if (a - b) % 3 == 0], float) / 12   # spread over the triangle
NEAR = np.array([(.98, .01, .01), (.01, .98, .01), (.01, .01, .98), (.49, .49, .02), (.49, .02, .49), (.02, .49, .49)])


def seen(tris, both):
    """Which triangles can be seen from outside. both: those drawn from behind too."""
    rays = RayMeshIntersector(trimesh.Trimesh(tris.reshape(-1, 3), np.arange(len(tris) * 3).reshape(-1, 3), process=False))
    way = np.cross(tris[:, 1] - tris[:, 0], tris[:, 2] - tris[:, 0]); size = np.linalg.norm(way, axis=1)
    way /= np.maximum(size, 1e-12)[:, None]
    ok = size < 1e-12     # a sliver has no side: kept
    for side in (1, -1):
        for w in np.concatenate([POINTS, NEAR]):
            at = np.einsum('i,tij->tj', w, tris) + way * side * 2e-4
            for d in WAYS:
                left = np.where(~ok & (way @ d * side > 0.02) & (both if side < 0 else True))[0]
                if len(left): ok[left[~rays.intersects_any(at[left], np.repeat(d[None], len(left), 0))]] = True
    return ok


def cull(path, dry):
    b = path.read_bytes(); n = struct.unpack('<I', b[12:16])[0]; g = json.loads(b[20:20 + n]); bin_ = b[28 + n:]
    if g.get('skins') or g['asset'].get('extras', {}).get('culled'): return
    def read(i):
        a = g['accessors'][i]; v = g['bufferViews'][a['bufferView']]; kind, wide = np.dtype(KINDS[a['componentType']]), WIDE[a['type']]
        at, step = v.get('byteOffset', 0) + a.get('byteOffset', 0), v.get('byteStride', 0) or kind.itemsize * wide
        raw = np.frombuffer(bin_, 'u1', step * (a['count'] - 1) + kind.itemsize * wide, at)
        return np.lib.stride_tricks.as_strided(raw, (a['count'], kind.itemsize * wide), (step, 1)).copy().view(kind).reshape(-1, wide)
    views, accessors, parts, at = [], [], [], 0
    def view(data, **more):
        nonlocal at
        pad = -len(data) & 3; views.append({'buffer': 0, 'byteOffset': at, 'byteLength': len(data), **more}); parts.append(data + bytes(pad)); at += len(data) + pad
        return len(views) - 1
    def put(array, like, target):
        a = {k: v for k, v in like.items() if k not in ('bufferView', 'byteOffset', 'count', 'min', 'max')}
        if 'min' in like: a.update(min=array.min(0).tolist(), max=array.max(0).tolist())
        accessors.append({**a, 'bufferView': view(array.tobytes(), target=target), 'count': len(array)}); return len(accessors) - 1
    was = now = 0
    for mesh in g['meshes']:
        kept, both, all_ = [], [], []
        for p in mesh['primitives']:
            tris = read(p['indices']).reshape(-1, 3); all_.append(read(p['attributes']['POSITION']).astype(float)[tris])
            both.append(np.full(len(tris), g['materials'][p['material']].get('doubleSided', False) if 'material' in p else False))
        ok = seen(np.concatenate(all_), np.concatenate(both)); first = 0
        for p, t in zip(mesh['primitives'], all_):
            mine = ok[first:first + len(t)]; first += len(t); was += len(t); now += mine.sum()
            if not mine.any(): continue     # a whole surface nobody sees
            used, index = np.unique(read(p['indices']).reshape(-1, 3)[mine], return_inverse=True); like = g['accessors'][p['indices']]
            p['attributes'] = {k: put(read(i)[used], g['accessors'][i], 34962) for k, i in p['attributes'].items()}
            p['indices'] = put(index.reshape(-1, 1).astype(KINDS[like['componentType']]), like, 34963); kept.append(p)
        mesh['primitives'] = kept
    g['asset']['extras'] = {'culled': True}     # left alone from now on
    for image in g.get('images', []):
        if 'bufferView' in image: v = g['bufferViews'][image['bufferView']]; o = v.get('byteOffset', 0); image['bufferView'] = view(bin_[o:o + v['byteLength']])
    if g.get('animations'): raise SystemExit(f'{path}: moves by itself, not supported')
    g.update(bufferViews=views, accessors=accessors, buffers=[{'byteLength': at}])
    text = json.dumps(g, separators=(',', ':')).encode(); text += b' ' * (-len(text) & 3)
    if not dry: path.write_bytes(struct.pack('<4sIII4s', b'glTF', 2, 28 + len(text) + at, len(text), b'JSON') + text + struct.pack('<I4s', at, b'BIN\0') + b''.join(parts))
    return was, now


files = [f for a in sys.argv[1:] if a != '--dry' for f in (sorted(Path(a).rglob('*.glb')) if Path(a).is_dir() else [Path(a)])]
total = np.zeros(2, int)
for f in files:
    if r := cull(f, '--dry' in sys.argv):
        total += r
        if r[1] < r[0]: print(f'{r[0]:6} to {r[1]:6}  {100 * (r[0] - r[1]) // r[0]:3}% less  {f}', flush=True)
print(f'{total[0]} to {total[1]} triangles in {len(files)} files')
