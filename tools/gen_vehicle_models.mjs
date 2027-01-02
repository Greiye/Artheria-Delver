// Vehicles from .marmor files, modelled in Marmor (https://github.com/AndreaDev3D/Marmor, GPL-3.0; a tool run here, none of it is in the game).
// Writes a .glb beside each: a node for every beginning of a part's name ("frame_rail" goes to "frame"), one surface with vertex colours in
// each, turned so that the front, -Y in Marmor, is -Z in Godot. A script that ends in bake() keeps its textures, as .jpg files beside the .glb
// (needs ffmpeg), and a node whose parts have a pivot() has its origin there.
// Run: node tools/gen_vehicle_models.mjs [name], python3 tools/cull_hidden.py <the .glb>, then godot --headless --path . --import
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { measure, shade, stored } from './nine_slice.mjs';

const MARMOR = process.env.MARMOR?.split(' ') ?? ['npx', '-y', 'marmor-3d@0.8.0'];
const ROOT = fileURLToPath(new URL('..', import.meta.url)), work = mkdtempSync(join(tmpdir(), 'marmor-'));
const VEHICLES = ['addons/steam_wagon/models/steam-wagon.marmor', 'addons/steam_garage/models/wagon-insides.marmor', 'addons/steam_jeep/models/jeep.marmor'];

// The pixel look with rims (tools/nine_slice.mjs), drawn by addons/pixel_style, for scripts without bake(). dim: the baked pictures used to darken the colours.
// The others follow once Mike likes it
const NINE = { jeep: { px: 40, rim: 2, dim: 0.75 } };

const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const spin = (v, [a, b, c, w]) => { const t = cross([a, b, c], v).map(q => 2 * q), u = cross([a, b, c], t); return v.map((q, i) => q + w * t[i] + u[i]); };
const round = ([x, y, z]) => [-x, y, -z];     // half a turn about Y

function convert(path) {
  const name = basename(path, '.marmor'), file = join(work, `${name}.glb`);
  execFileSync(MARMOR[0], [...MARMOR.slice(1), 'eval', '--scene', '--out', file, join(ROOT, path)], { stdio: ['ignore', 'ignore', 'inherit'] });
  const b = readFileSync(file), n = b.readUInt32LE(12), g = JSON.parse(b.subarray(20, 20 + n)), bin = b.subarray(28 + n);
  const read = i => {
    const a = g.accessors[i], at = bin.byteOffset + (g.bufferViews[a.bufferView].byteOffset ?? 0) + (a.byteOffset ?? 0);
    const [T, w] = [{ 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array }[a.componentType], { VEC2: 2, VEC3: 3, VEC4: 4 }[a.type] ?? 1];
    return new T(bin.buffer.slice(at, at + a.count * w * T.BYTES_PER_ELEMENT));
  };
  const maps = g.materials[0].pbrMetallicRoughness.baseColorTexture && g.materials[0], nine = NINE[name], own = maps || nine, out = {};      // own: nodes stand round their pivots
  for (const node of g.scenes[g.scene ?? 0].nodes.map(i => g.nodes[i])) {
    if (node.children || node.matrix || node.scale?.some(s => Math.abs(s - 1) > 1e-6)) throw new Error(`${name}: ${node.name} is not simply placed`);
    const s = out[node.name.split(/[_.]/)[0]] ??= { pos: [], nor: [], col: [], idx: [], seen: new Map(), uv: [], uv2: [], rim: [], tan: [], at: node.translation ?? [0, 0, 0] };
    const q = node.rotation ?? [0, 0, 0, 1], to = own ? [0, 0, 0] : node.translation ?? [0, 0, 0];
    if (own && s.at.some((v, i) => Math.abs(v - (node.translation?.[i] ?? 0)) > 1e-5)) throw new Error(`${name}: ${node.name} has another pivot than the rest of its node`);
    for (const p of g.meshes[node.mesh].primitives) {
      if (maps) {
        const first = s.pos.length / 3, [pos, nor, uv, tan] = ['POSITION', 'NORMAL', 'TEXCOORD_0', 'TANGENT'].map(k => read(p.attributes[k]));
        for (let i = 0; i < pos.length; i += 3) { s.pos.push(...round(pos.slice(i, i + 3))); s.nor.push(...round(nor.slice(i, i + 3))); }
        for (let i = 0; i < tan.length; i += 4) s.tan.push(...round(tan.slice(i, i + 3)), tan[i + 3]);
        s.uv.push(...uv);
        for (const i of read(p.indices)) s.idx.push(first + i);
        continue;
      }
      const mat = g.materials[p.material], color = mat.pbrMetallicRoughness.baseColorFactor.slice(0, 3).map(c => nine ? c * nine.dim * shade(mat.name) : c), pos = read(p.attributes.POSITION), nor = read(p.attributes.NORMAL), idx = [...read(p.indices)];
      const spot = i => round(spin([...pos.slice(i * 3, i * 3 + 3)], q).map((v, k) => v + to[k]));
      const faces = nine && measure(idx.flatMap((_, k) => k % 3 ? [] : [idx.slice(k, k + 3).map(spot)]), { mat: mat.name, ...nine }).flat();
      for (const [k, i] of idx.entries()) {
        const at = spot(i), face = nine ? faces[k] : { uv: [], uv2: [], rim: [] }, way = round(spin([...nor.slice(i * 3, i * 3 + 3)], q));
        const key = [...at, ...way, ...color, ...face.uv, ...face.uv2, ...face.rim].map(v => v.toFixed(4)).join();
        if (!s.seen.has(key)) { s.seen.set(key, s.seen.size); s.pos.push(...at); s.nor.push(...way); s.col.push(...color); s.uv.push(...face.uv); s.uv2.push(...face.uv2); s.rim.push(...face.rim); }
        s.idx.push(s.seen.get(key));
      }
    }
  }
  const parts = [], bufferViews = [], accessors = [], names = Object.keys(out); let at = 0, tris = 0;
  const put = (data, type, componentType, target, more) => {
    const bytes = Buffer.from(data.buffer), pad = -bytes.length & 3;
    bufferViews.push({ buffer: 0, byteOffset: at, byteLength: bytes.length, target }); parts.push(bytes, Buffer.alloc(pad)); at += bytes.length + pad;
    return accessors.push({ bufferView: bufferViews.length - 1, componentType, count: data.length / ({ VEC2: 2, VEC3: 3, VEC4: 4 }[type] ?? 1), type, ...more }) - 1;
  };
  const f = a => new Float32Array(a), ends = (a, pick) => [0, 1, 2].map(k => a.reduce((m, v, i) => i % 3 === k ? pick(m, v) : m, a[k]));
  const meshes = names.map(k => {
    const s = out[k], pos = f(s.pos); tris += s.idx.length / 3;
    if (pos.length / 3 > 65535) throw new Error(`${name}: ${k} has too many corners`);
    return { name: k, primitives: [{ material: 0, attributes: { POSITION: put(pos, 'VEC3', 5126, 34962, { min: ends(pos, Math.min), max: ends(pos, Math.max) }), NORMAL: put(f(s.nor), 'VEC3', 5126, 34962), ...(maps ? { TEXCOORD_0: put(f(s.uv), 'VEC2', 5126, 34962), TANGENT: put(f(s.tan), 'VEC4', 5126, 34962) } : { COLOR_0: put(f(s.col), 'VEC3', 5126, 34962), ...(nine ? { TEXCOORD_0: put(f(s.uv), 'VEC2', 5126, 34962), ...stored(s, put) } : {}) }) }, indices: put(new Uint16Array(s.idx), 'SCALAR', 5123, 34963) }] };
  });
  // Colour at full size, the rest at half. Pure metal is black where there is nothing bright to mirror, so it is held back
  const sheets = maps ? [[maps.pbrMetallicRoughness.baseColorTexture, 'color', 1], [maps.occlusionTexture, 'orm', 2], [maps.normalTexture, 'normal', 2]].map(([map, kind, by]) => {
    const view = g.bufferViews[g.images[g.textures[map.index].source].bufferView], from = join(work, `${kind}.png`), to = `${name}_${kind}.jpg`;
    writeFileSync(from, bin.subarray(view.byteOffset, view.byteOffset + view.byteLength));
    execFileSync('ffmpeg', ['-v', 'error', '-y', '-i', from, '-vf', `scale=iw/${by}:-1`, '-pix_fmt', 'yuvj444p', '-q:v', '4', join(ROOT, path, '..', to)]);
    return { uri: to };
  }) : undefined;
  const material = maps ? { name, pbrMetallicRoughness: { metallicFactor: 0.45, roughnessFactor: 1, baseColorTexture: { index: 0 }, metallicRoughnessTexture: { index: 1 } }, occlusionTexture: { index: 1 }, normalTexture: { index: 2 } } : { name: nine ? 'nine' : 'painted', pbrMetallicRoughness: { metallicFactor: 0, roughnessFactor: 0.8 } };
  let json = Buffer.from(JSON.stringify({
    asset: { version: '2.0', generator: 'gen_vehicle_models.mjs' }, scene: 0, scenes: [{ nodes: names.map((_, i) => i) }], nodes: names.map((k, i) => ({ mesh: i, name: k, ...(own ? { translation: round(out[k].at) } : {}) })),
    meshes, materials: [material], ...(sheets ? { images: sheets, textures: sheets.map((_, i) => ({ source: i })) } : {}), accessors, bufferViews, buffers: [{ byteLength: at }],
  }));
  json = Buffer.concat([json, Buffer.alloc(-json.length & 3, ' ')]);
  const head = Buffer.alloc(20), mid = Buffer.alloc(8);
  head.write('glTF'); head.writeUInt32LE(2, 4); head.writeUInt32LE(28 + json.length + at, 8); head.writeUInt32LE(json.length, 12); head.write('JSON', 16);
  mid.writeUInt32LE(at); mid.write('BIN\0', 4);
  writeFileSync(join(ROOT, path.replace(/\.marmor$/, '.glb')), Buffer.concat([head, json, mid, ...parts]));
  console.log(name.padEnd(14), String(tris).padStart(6), 'tris', names.join(' '));
}
for (const path of VEHICLES) if (!process.argv[2] || path.includes(process.argv[2])) convert(path);
