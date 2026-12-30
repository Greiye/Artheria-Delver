// Vehicles from .marmor files, modelled in Marmor (https://github.com/AndreaDev3D/Marmor, GPL-3.0; a tool run here, none of it is in the game).
// Writes a .glb beside each: a node for every beginning of a part's name ("frame_rail" goes to "frame"), one surface with vertex colours in
// each, turned so that the front, -Y in Marmor, is -Z in Godot.
// Run: node tools/gen_vehicle_models.mjs [name], then godot --headless --path . --import
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const MARMOR = process.env.MARMOR?.split(' ') ?? ['npx', '-y', 'marmor-3d@0.8.0'];
const ROOT = fileURLToPath(new URL('..', import.meta.url)), work = mkdtempSync(join(tmpdir(), 'marmor-'));
const VEHICLES = ['addons/steam_wagon/models/steam-wagon.marmor', 'addons/steam_garage/models/wagon-insides.marmor'];

const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const spin = (v, [a, b, c, w]) => { const t = cross([a, b, c], v).map(q => 2 * q), u = cross([a, b, c], t); return v.map((q, i) => q + w * t[i] + u[i]); };
const round = ([x, y, z]) => [-x, y, -z];     // half a turn about Y

function convert(path) {
  const name = basename(path, '.marmor'), file = join(work, `${name}.glb`);
  execFileSync(MARMOR[0], [...MARMOR.slice(1), 'eval', '--scene', '--out', file, join(ROOT, path)], { stdio: ['ignore', 'ignore', 'inherit'] });
  const b = readFileSync(file), n = b.readUInt32LE(12), g = JSON.parse(b.subarray(20, 20 + n)), bin = b.subarray(28 + n);
  const read = i => {
    const a = g.accessors[i], at = bin.byteOffset + (g.bufferViews[a.bufferView].byteOffset ?? 0) + (a.byteOffset ?? 0);
    const [T, w] = [{ 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array }[a.componentType], a.type === 'VEC3' ? 3 : 1];
    return new T(bin.buffer.slice(at, at + a.count * w * T.BYTES_PER_ELEMENT));
  };
  const out = {};
  for (const node of g.scenes[g.scene ?? 0].nodes.map(i => g.nodes[i])) {
    if (node.children || node.matrix || node.scale?.some(s => Math.abs(s - 1) > 1e-6)) throw new Error(`${name}: ${node.name} is not simply placed`);
    const s = out[node.name.split(/[_.]/)[0]] ??= { pos: [], nor: [], col: [], idx: [], seen: new Map() };
    const q = node.rotation ?? [0, 0, 0, 1], to = node.translation ?? [0, 0, 0];
    for (const p of g.meshes[node.mesh].primitives) {
      const color = g.materials[p.material].pbrMetallicRoughness.baseColorFactor.slice(0, 3), pos = read(p.attributes.POSITION), nor = read(p.attributes.NORMAL);
      for (const i of read(p.indices)) {
        const at = round(spin([...pos.slice(i * 3, i * 3 + 3)], q).map((v, k) => v + to[k])), way = round(spin([...nor.slice(i * 3, i * 3 + 3)], q));
        const key = [...at, ...way, ...color].map(v => v.toFixed(4)).join();
        if (!s.seen.has(key)) { s.seen.set(key, s.seen.size); s.pos.push(...at); s.nor.push(...way); s.col.push(...color); }
        s.idx.push(s.seen.get(key));
      }
    }
  }
  const parts = [], bufferViews = [], accessors = [], names = Object.keys(out); let at = 0, tris = 0;
  const put = (data, type, componentType, target, more) => {
    const bytes = Buffer.from(data.buffer), pad = -bytes.length & 3;
    bufferViews.push({ buffer: 0, byteOffset: at, byteLength: bytes.length, target }); parts.push(bytes, Buffer.alloc(pad)); at += bytes.length + pad;
    return accessors.push({ bufferView: bufferViews.length - 1, componentType, count: data.length / (type === 'VEC3' ? 3 : 1), type, ...more }) - 1;
  };
  const f = a => new Float32Array(a), ends = (a, pick) => [0, 1, 2].map(k => a.reduce((m, v, i) => i % 3 === k ? pick(m, v) : m, a[k]));
  const meshes = names.map(k => {
    const s = out[k], pos = f(s.pos); tris += s.idx.length / 3;
    if (pos.length / 3 > 65535) throw new Error(`${name}: ${k} has too many corners`);
    return { name: k, primitives: [{ material: 0, attributes: { POSITION: put(pos, 'VEC3', 5126, 34962, { min: ends(pos, Math.min), max: ends(pos, Math.max) }), NORMAL: put(f(s.nor), 'VEC3', 5126, 34962), COLOR_0: put(f(s.col), 'VEC3', 5126, 34962) }, indices: put(new Uint16Array(s.idx), 'SCALAR', 5123, 34963) }] };
  });
  let json = Buffer.from(JSON.stringify({
    asset: { version: '2.0', generator: 'gen_vehicle_models.mjs' }, scene: 0, scenes: [{ nodes: names.map((_, i) => i) }], nodes: names.map((k, i) => ({ mesh: i, name: k })),
    meshes, materials: [{ name: 'painted', pbrMetallicRoughness: { metallicFactor: 0, roughnessFactor: 0.8 } }], accessors, bufferViews, buffers: [{ byteLength: at }],
  }));
  json = Buffer.concat([json, Buffer.alloc(-json.length & 3, ' ')]);
  const head = Buffer.alloc(20), mid = Buffer.alloc(8);
  head.write('glTF'); head.writeUInt32LE(2, 4); head.writeUInt32LE(28 + json.length + at, 8); head.writeUInt32LE(json.length, 12); head.write('JSON', 16);
  mid.writeUInt32LE(at); mid.write('BIN\0', 4);
  writeFileSync(join(ROOT, path.replace(/\.marmor$/, '.glb')), Buffer.concat([head, json, mid, ...parts]));
  console.log(name.padEnd(14), String(tris).padStart(6), 'tris', names.join(' '));
}
for (const path of VEHICLES) if (!process.argv[2] || path.includes(process.argv[2])) convert(path);
