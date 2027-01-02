// Weapons and armor from addons/parkour_weapons/models/*.marmor, modelled in Marmor
// (https://github.com/AndreaDev3D/Marmor, GPL-3.0; a tool run here, none of it is in the game).
// Writes a .glb beside each: a node per group below, a surface per material (wood, metal, leather), vertex colours,
// and texture coordinates with the grain along the weapon. WeaponModels.Part puts the textures on.
// The same .marmor files make Artheria: Architect's Armory (its tools/marmor); change both.
// The vehicles are made the same way: *.marmor in their own addon, with the parts that move as nodes round their own pivot (PIVOTS).
// Run: node tools/gen_weapon_models.mjs [name], python3 tools/cull_hidden.py <the .glb>, then godot --headless --path . --import
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';
import { measure, shade, stored } from './nine_slice.mjs';

const MARMOR = process.env.MARMOR?.split(' ') ?? ['npx', '-y', 'marmor-3d@0.8.0'];
const WEAPONS = '../addons/parkour_weapons/models/', YARD = '../demo/training/models/',
  TRAINING = ['arch', 'brazier', 'post-dummy', 'straw-target', 'target-tree', 'weapon-stand', 'banner', 'barrel', 'signpost', 'timber-tower'],
  DIRS = { motorcycle: '../addons/steam_motorcycle/models/', ...Object.fromEntries(TRAINING.map(name => [name, YARD])) }, work = mkdtempSync(tmpdir() + '/marmor-');
const MADE_OF = { steel: 'metal', iron: 'metal', plate: 'metal', dark: 'metal', brass: 'metal', wood: 'wood', leather: 'leather', string: 'leather', oak: 'wood', hide: 'leather', paint: 'leather', linen: 'leather',
  rubber: 'leather', coal: 'leather', ember: 'ember', lamp: 'lamp', lamp_back: 'lamp_back', stone: 'stone', straw: 'straw', plaster: 'plaster', shingle: 'shingle' };
const BRIGHTER = 1 / 0.8;  // the textures average 0.8 of white
const TILES = 4;           // a metre, 64 texels each

// The pixel look with rims (tools/nine_slice.mjs): one surface for all but what glows, drawn by addons/pixel_style. The others follow once Mike likes it
const NINE = { longsword: { px: 80, rim: 1 }, barrel: { px: 40, rim: 3 }, 'timber-tower': { px: 20, rim: 4 } };

// Group: the parts in it. A part in no group goes to the first.
const GROUPS = {
  longsword: { grip: /grip|band/, blade: /blade/, guard: /guard/, pommel: /pommel/ },
  foil: { all: /./ }, dagger: { all: /./ }, spear: { all: /./ }, axe: { all: /./ }, staff: { all: /./ }, bow: { all: /./ }, warhammer: { all: /./ },
  mace: { all: /./ }, halberd: { all: /./ }, crossbow: { all: /./ }, pistol: { all: /./ }, hammer: { all: /./ }, 'round-shield': { all: /./ }, 'kite-shield': { all: /./ },
  // A group a bone. Those of the left side are used for the right one too, mirrored by the game.
  'plate-armor': {
    chest: /cuirass|gorget|ridge|rivet$|rivet_\d/, hips: /belt|buckle/, tasset: /tasset/, head: /helmet|crest|visor|slit|hole/,
    arm: /pauldron|lame|guardplate|^spike|rivet_l|rerebrace/, forearm: /elbow|vambrace|cuff|armspike/, hand: /fist/,
    thigh: /cuisse/, shin: /knee|wing|greave/, foot: /sabaton/,
  },
  'leather-armor': {
    chest: /jerkin|collar|chestplate|stud/, hips: /belt|buckle|pouch/, tasset: /skirt/, arm: /shoulder/, forearm: /bracer|wrist/,
    thigh: /pad/, shin: /knee|boot/, foot: /shoe/,
  },
  helmet: { head: /./ },
  gauntlet: { thumb: /^thumb$/, thumbtip: /thumbend/, fingers: /finger/, tips: /tip/, hand: /palm|back|knuckle/, forearm: /./ },
  boot: { foot: /^foot/, shin: /./ },
  ...Object.fromEntries(TRAINING.map(name => [name, { all: /./ }])),      // the castle yard's props
  motorcycle: {
    steering: /steering|grips|gauge|dial|lantern|light_F|guard_F/, wheel_F: /(tyre|rim)_F/, wheel_R: /(tyre|rim)_R|crank/,
    piston_L: /piston_L/, piston_R: /piston_R/, conrod_L: /conrod_L/, conrod_R: /conrod_R/, body: /./,
  },
};
// Where such a group turns: glTF metres, y up, the front toward +Z
const PIVOTS = {
  motorcycle: {
    steering: [0, 0.79, 0.4375], wheel_F: [0, 0.34, 0.75], wheel_R: [0, 0.34, -0.75],
    piston_L: [0, 0.34, 0], piston_R: [0, 0.34, 0], conrod_L: [0, 0.34, 0], conrod_R: [0, 0.34, 0],
  },
};

const add = (a, b) => a.map((v, i) => v + b[i]), dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const unit = a => { const l = Math.hypot(...a) || 1; return a.map(v => v / l); };
const spin = (v, [a, b, c, w]) => { const t = cross([a, b, c], v).map(q => 2 * q); return add(v.map((q, i) => q + w * t[i]), cross([a, b, c], t)); };

function convert(name, groups) {
  const DIR = new URL(DIRS[name] ?? WEAPONS, import.meta.url), pivots = PIVOTS[name] ?? {};
  const file = `${work}/${name}.glb`;
  execFileSync(MARMOR[0], [...MARMOR.slice(1), 'eval', '--scene', '--out', file, fileURLToPath(new URL(`${name}.marmor`, DIR))], { stdio: ['ignore', 'ignore', 'inherit'] });
  const b = readFileSync(file), n = b.readUInt32LE(12), g = JSON.parse(b.subarray(20, 20 + n)), bin = b.subarray(28 + n);
  const read = i => {
    const a = g.accessors[i], v = g.bufferViews[a.bufferView], at = bin.byteOffset + (v.byteOffset ?? 0) + (a.byteOffset ?? 0);
    const [T, w] = [{ 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array }[a.componentType], a.type === 'VEC3' ? 3 : 1];
    return new T(bin.buffer.slice(at, at + a.count * w * T.BYTES_PER_ELEMENT));
  };
  const out = {};  // group: material: surface
  for (const node of g.scenes[g.scene ?? 0].nodes.map(i => g.nodes[i])) {
    if (node.children || node.matrix || node.scale?.some(s => Math.abs(s - 1) > 1e-6)) throw new Error(`${name}: ${node.name} is not simply placed`);
    const group = Object.keys(groups).find(k => groups[k].test(node.name));
    if (!group) throw new Error(`${name}: ${node.name} is in no group`);
    for (const p of g.meshes[node.mesh].primitives) {
      const paint = g.materials[p.material], stuff = MADE_OF[paint.name] ?? 'metal', pos = read(p.attributes.POSITION), nor = read(p.attributes.NORMAL), idx = [...read(p.indices)];
      const nine = NINE[name] && !/ember|lamp/.test(stuff), kind = nine ? 'nine' : stuff, q = node.rotation ?? [0, 0, 0, 1], spot = i => add(spin([...pos.slice(i * 3, i * 3 + 3)], q), node.translation ?? [0, 0, 0]);
      const s = (out[group] ??= {})[kind] ??= { pos: [], nor: [], uv: [], uv2: [], rim: [], col: [], idx: [], seen: new Map() };
      const faces = nine && measure(idx.flatMap((_, k) => k % 3 ? [] : [idx.slice(k, k + 3).map(spot)]), { mat: paint.name, ...NINE[name] }).flat();
      for (const [k, i] of idx.entries()) {
        const at = spot(i), way = spin([...nor.slice(i * 3, i * 3 + 3)], q), face = faces && faces[k];
        const key = [...at, ...way, paint.name, ...(face ? [...face.uv, ...face.uv2, ...face.rim] : [])].map(v => v.toFixed?.(4) ?? v).join();
        if (!s.seen.has(key)) {
          s.seen.set(key, s.seen.size);
          const grain = Math.abs(way[1]) > 0.9 ? [1, 0, 0] : [0, 1, 0], u = unit(cross(grain, way)), v = cross(way, u);
          s.pos.push(...at); s.nor.push(...way); s.uv.push(...(face ? face.uv : [dot(at, u) * TILES, dot(at, v) * TILES]));
          if (face) { s.uv2.push(...face.uv2); s.rim.push(...face.rim); }
          s.col.push(...paint.pbrMetallicRoughness.baseColorFactor.slice(0, 3).map(c => face ? c * shade(paint.name) : Math.min(1, c * BRIGHTER)));
        }
        s.idx.push(s.seen.get(key));
      }
    }
  }
  const parts = [], views = [], accessors = [], kinds = [...new Set(Object.values(out).flatMap(Object.keys))].sort(); let at = 0, tris = 0;
  const put = (data, type, componentType, target, more) => {
    const bytes = Buffer.from(data.buffer), pad = -bytes.length & 3, width = { SCALAR: 1, VEC2: 2, VEC3: 3 }[type];
    views.push({ buffer: 0, byteOffset: at, byteLength: bytes.length, target }); parts.push(bytes, Buffer.alloc(pad)); at += bytes.length + pad;
    return accessors.push({ bufferView: views.length - 1, componentType, count: data.length / width, type, ...more }) - 1;
  };
  const f = a => new Float32Array(a), names = Object.keys(out), ends = (a, pick) => [0, 1, 2].map(k => pick(...a.filter((_, i) => i % 3 === k)));
  const meshes = names.map(k => ({ name: k, primitives: Object.entries(out[k]).map(([kind, s]) => {
    tris += s.idx.length / 3; const pos = f(s.pos.map((v, i) => v - (pivots[k]?.[i % 3] ?? 0)));
    return { material: kinds.indexOf(kind), attributes: { POSITION: put(pos, 'VEC3', 5126, 34962, { min: ends([...pos], Math.min), max: ends([...pos], Math.max) }), NORMAL: put(f(s.nor), 'VEC3', 5126, 34962), TEXCOORD_0: put(f(s.uv), 'VEC2', 5126, 34962), COLOR_0: put(f(s.col), 'VEC3', 5126, 34962), ...stored(s, put) }, indices: put(new Uint16Array(s.idx), 'SCALAR', 5123, 34963) };
  }) }));
  let json = Buffer.from(JSON.stringify({
    asset: { version: '2.0', generator: 'gen_weapon_models.mjs' }, scene: 0, scenes: [{ nodes: names.map((_, i) => i) }], nodes: names.map((k, i) => ({ mesh: i, name: k, translation: pivots[k] })),
    meshes, materials: kinds.map(k => ({ name: k, pbrMetallicRoughness: { metallicFactor: 0, roughnessFactor: 1 } })), accessors, bufferViews: views, buffers: [{ byteLength: at }],
  }));
  json = Buffer.concat([json, Buffer.alloc(-json.length & 3, ' ')]);
  const head = Buffer.alloc(20), mid = Buffer.alloc(8);
  head.write('glTF'); head.writeUInt32LE(2, 4); head.writeUInt32LE(28 + json.length + at, 8); head.writeUInt32LE(json.length, 12); head.write('JSON', 16);
  mid.writeUInt32LE(at); mid.write('BIN\0', 4);
  writeFileSync(new URL(`${name}.glb`, DIR), Buffer.concat([head, json, mid, ...parts]));
  console.log(name.padEnd(14), String(tris).padStart(5), 'tris', names.map(k => `${k}(${Object.keys(out[k])})`).join(' '));
}
for (const [name, groups] of Object.entries(GROUPS)) if (!process.argv[2] || process.argv[2] === name) convert(name, groups);
