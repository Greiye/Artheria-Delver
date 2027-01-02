// Measures the faces of a model for addons/pixel_style/pixel_rim.gdshader (stored = true), so that a pixel picture's rim keeps its size on any shape.
// Used by gen_weapon_models.mjs and gen_vehicle_models.mjs, which give it each part as the .marmor file made it, before parts are joined.
//   box         a rim on all four sides of every face
//   round       (cylinder, pipe, wheel, barrel) a rim at both ends, the middle runs around in whole pieces
//   cut-out     (blade, plate, gable) the rim follows the outline. No rim where two faces meet almost flat, as along a blade's ridge
//   small, ball plain colour
// Each corner gets: uv, pixels in the middle of the tile; uv2, the tile and its rim; rim, pixels to four edges. No triangle is added.

// Places in the sheet, drawn by tools/nine_tiles.py. piece: [pixels of one piece across, along]. up: courses lie level instead of along the part.
// whole: the tile for what is turned or too narrow for two boards, without joints. shade: the metals used to mirror, which took this much of their colour
export const TILES = {
  plain: { at: 0 }, wood: { at: 1, piece: [8, 0], whole: 12 }, iron: { at: 2, shade: 0.6 }, steel: { at: 3, shade: 0.6 }, brass: { at: 4, shade: 0.6 }, leather: { at: 5 }, stone: { at: 6, piece: [0, 8], up: true }, cloth: { at: 7 },
  plaster: { at: 8, up: true }, shingle: { at: 9, piece: [8, 6], up: true }, rubber: { at: 10 }, rope: { at: 11, piece: [4, 0], bare: true },
};
// From the name in mat()
const TILE_OF = {
  oak: 'wood', wood: 'wood', dark: 'iron', iron: 'iron', plate: 'iron', steel: 'steel', brass: 'brass', bronze: 'brass', copper: 'brass', copperpipe: 'brass', leather: 'leather', hide: 'leather', string: 'rope', rope: 'rope',
  stone: 'stone', linen: 'cloth', cloth: 'cloth', paint: 'cloth', plaster: 'plaster', shingle: 'shingle', tyre: 'rubber', rubber: 'rubber',
};
export const shade = mat => mat === 'dark' ? 1 : TILES[TILE_OF[mat]]?.shade ?? 1;      // black iron has none to lose
const FAR = 999, FLAT = Math.cos(2 * Math.PI / 180), SOFT = Math.cos(32 * Math.PI / 180);

const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]], add = (a, b, k = 1) => [a[0] + b[0] * k, a[1] + b[1] * k, a[2] + b[2] * k], dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]], long = a => Math.hypot(...a), unit = a => { const l = long(a) || 1; return a.map(v => v / l); };
const off = (a, n) => unit(add(a, n, -dot(a, n)));     // what of a lies in the plane of n
class Sets { constructor(n) { this.of = Array.from({ length: n }, (_, i) => i); } find(i) { while (this.of[i] !== i) i = this.of[i] = this.of[this.of[i]]; return i; } join(a, b) { this.of[this.find(a)] = this.find(b); }
  all() { const m = new Map(); this.of.forEach((_, i) => { const r = this.find(i); m.has(r) ? m.get(r).push(i) : m.set(r, [i]); }); return [...m.values()]; } }

// tris: [[corner, corner, corner], ...], a corner [x, y, z] in metres with y up. Gives for each triangle three { uv, uv2, rim }
// px: pixels a metre. rim: pixels, at most 8. Both as in the pixel style's rules: buildings 20 and 4 to 8, vehicles and props 40 and 2 or 3, weapons 80 and 1
export function measure(tris, { mat, px, rim }) {
  const tile = TILES[TILE_OF[mat] ?? 'plain'], ids = new Map(), at = [];
  const faces = tris.map(t => t.map(p => { const key = p.map(v => Math.round(v * 2e4)).join(); if (!ids.has(key)) { ids.set(key, at.length); at.push(p.map(v => v * px)); } return ids.get(key); }));
  const out = new Array(tris.length), bodies = new Sets(at.length);
  for (const [a, b, c] of faces) { bodies.join(a, b); bodies.join(a, c); }
  const bodyOf = new Map();
  faces.forEach((f, i) => { const k = bodies.find(f[0]); bodyOf.has(k) ? bodyOf.get(k).push(i) : bodyOf.set(k, [i]); });
  for (const body of bodyOf.values()) measureBody(body, faces, at, tile, rim, out);
  return out;
}

function measureBody(body, faces, at, tile, rim, out) {
  const normal = new Map(body.map(i => { const [a, b, c] = faces[i].map(k => at[k]); return [i, unit(cross(sub(b, a), sub(c, a)))]; }));
  const points = [...new Set(body.flatMap(i => faces[i]))], turn = axisOf(points, body, normal, at), plain = (i, t = TILES.plain) => out[i] = faces[i].map(() => ({ uv: [0, 0], uv2: [t.at, 0], rim: [FAR, FAR, FAR, FAR] }));
  let rest = body;
  if (turn) rest = measureRound(body, faces, at, tile, rim, out, turn, normal, plain);

  // Flat faces: triangles in one plane that share an edge
  const edges = new Map(), sets = new Sets(faces.length), name = (a, b) => a < b ? a + ',' + b : b + ',' + a;
  for (const i of body) faces[i].forEach((a, k) => { const key = name(a, faces[i][(k + 1) % 3]); edges.has(key) ? edges.get(key).push(i) : edges.set(key, [i]); });
  const free = new Set(rest);
  for (const [a, b] of edges.values()) if (b !== undefined && free.has(a) && free.has(b) && dot(normal.get(a), normal.get(b)) > FLAT) sets.join(a, b);
  const grain = tile.up ? [0, 1, 0] : longest(edges, normal, at);
  const flats = new Map();
  for (const i of rest) { const k = sets.find(i); flats.has(k) ? flats.get(k).push(i) : flats.set(k, [i]); }
  for (const flat of flats.values()) {
    const n = normal.get(flat[0]), sides = [], mine = new Set(flat);
    for (const i of flat) faces[i].forEach((a, k) => {
      const b = faces[i][(k + 1) % 3], with_ = edges.get(name(a, b));
      if (with_.some(j => j !== i && mine.has(j))) return;
      const over = with_.find(j => j !== i);
      sides.push({ a: at[a], b: at[b], along: unit(sub(at[b], at[a])), hard: over === undefined || dot(n, normal.get(over)) < SOFT });
    });
    const far = widest(sides), broad = tile.up ? 0 : reach(sides, cross(far, n)), strip = !tile.up && reach(sides, far) > 3 * broad;      // bars joined into one body each keep their own grain
    const v = strip || Math.abs(dot(grain, n)) > 0.95 ? far : off(grain, n), u = cross(v, n), corners = [...new Set(flat.flatMap(i => faces[i]))];
    const span = d => { const s = corners.map(c => dot(at[c], d)); return [Math.min(...s), Math.max(...s)]; };
    const [[u0, u1], [v0, v1]] = [span(u), span(v)], [w, h] = [u1 - u0, v1 - v0], area = flat.reduce((s, i) => { const [a, b, c] = faces[i].map(k => at[k]); return s + long(cross(sub(b, a), sub(c, a))) / 2; }, 0);
    if (Math.min(w, h) < 1.2 && Math.max(w, h) < 4) { flat.forEach(i => plain(i)); continue; }      // bolts, and the chamfers of small things
    const square = area > 0.985 * w * h, room = s => Math.floor((s - 1) / 2);
    const across = fitted(w, square ? Math.min(rim, Math.max(0, room(w))) : 0, tile.piece?.[0]), along = fitted(h, square && tile.piece?.[1] ? Math.min(rim, Math.max(0, room(h))) : 0, tile.piece?.[1]);
    const place = tile.whole && w < 12 ? tile.whole : tile.at, shift = tile.piece?.[1] ? 0 : Math.round(Math.abs(u0 * 7 + v0 * 13 + dot(at[corners[0]], n) * 5)) % 48;      // so that joints are not all at one height
    const mid = p => [across(dot(p, u) - u0), along(v1 - dot(p, v)) + shift];
    if (tile.bare) { for (const i of flat) out[i] = faces[i].map(k => ({ uv: mid(at[k]), uv2: [tile.at, 0], rim: [FAR, FAR, FAR, FAR] })); continue; }
    if (square) {
      const is = (d, end) => sides.some(s => s.hard && Math.abs(dot(s.along, d)) < 0.05 && Math.abs(dot(s.a, d) - end) < 0.05), b = Math.min(rim, Math.max(room(w), room(h)));
      const [left, right, top, bottom] = [is(u, u0), is(u, u1), is(v, v1), is(v, v0)], [wide, high] = [room(w) >= b, room(h) >= b];
      // Too narrow for the whole rim: a thinner one if that leaves a middle, else only at its ends
      const thin = Math.min(room(w), room(h)) >= 1 ? Math.min(rim, room(w), room(h)) : 0, use = thin || b;
      for (const i of flat) out[i] = faces[i].map(k => { const [x, y] = [dot(at[k], u), dot(at[k], v)];
        return { uv: mid(at[k]), uv2: [place, Math.max(use, 0)], rim: [left && (thin || wide) ? x - u0 : FAR, right && (thin || wide) ? u1 - x : FAR, top && (thin || high) ? v1 - y : FAR, bottom && (thin || high) ? y - v0 : FAR] }; });
      continue;
    }
    const hard = sides.filter(s => s.hard).map(s => ({ ...s, in: cross(n, s.along) })), deep = Math.max(...flat.map(i => { const c = middleOf(faces[i].map(k => at[k])); return Math.min(...hard.map(s => gap(c, s)), FAR); }));
    const use = Math.min(rim, Math.max(1, Math.floor(deep * 1.5)));
    for (const i of flat) {
      const t = faces[i].map(k => at[k]), picked = nearest(t, hard, use);
      out[i] = t.map(p => ({ uv: mid(p), uv2: [place, hard.length ? -use : 0], rim: [0, 1, 2, 3].map(k => picked[k] ? Math.min(FAR, dot(sub(p, picked[k].a), picked[k].in)) : FAR) }));
    }
  }
}

const middleOf = t => [0, 1, 2].map(k => (t[0][k] + t[1][k] + t[2][k]) / 3);
const gap = (p, s) => { const l = long(sub(s.b, s.a)), t = Math.max(0, Math.min(l, dot(sub(p, s.a), s.along))); return long(sub(p, add(s.a, s.along, t))); };      // to the edge itself, not its line
const widest = sides => { const s = sides.reduce((m, s) => long(sub(s.b, s.a)) > long(sub(m.b, m.a)) ? s : m); return s.along; };
const reach = (sides, d) => { const s = sides.map(q => dot(q.a, d)); return Math.max(...s) - Math.min(...s); };
const SPOTS = []; for (let a = 0; a <= 7; a++) for (let b = 0; a + b <= 7; b++) SPOTS.push([a / 7, b / 7, (7 - a - b) / 7]);

// The at most four edges whose lines tell best how far each spot of a triangle is from the outline. Straight lines blend without error over a triangle, so none has to be cut up
function nearest(t, hard, use) {
  const spots = SPOTS.map(w => [0, 1, 2].map(k => w[0] * t[0][k] + w[1] * t[1][k] + w[2] * t[2][k])), cap = use + 0.5, want = spots.map(p => Math.min(cap, ...hard.map(s => gap(p, s))));
  const ways = hard.map(s => ({ s, far: spots.map(p => dot(sub(p, s.a), s.in)) })).filter(w => w.far.some((d, i) => d < cap && Math.abs(d - want[i]) < 0.05));
  const picked = []; let now = spots.map(() => cap), wrong = d => d.reduce((e, v, i) => e + (Math.max(v, 0) - want[i]) ** 2, 0);
  while (picked.length < 4) {
    let best, least = wrong(now) - 1e-3;
    for (const w of ways) { const then = now.map((v, i) => Math.min(v, w.far[i])), e = wrong(then); if (e < least) (least = e, best = [w, then]); }
    if (!best) break;
    picked.push(best[0].s); now = best[1];
  }
  return picked;
}

// Middle pixels for a place between two ends, so that whole pieces fit. Under one piece wide, a cut of its body
function fitted(whole, rim, piece) {
  if (!piece) return d => d;
  const inner = whole - 2 * rim;
  if (inner < piece * 0.75) return d => d - rim + 1;
  const give = Math.max(1, Math.round(inner / piece)) * piece / inner;
  return d => (d - rim) * give;
}

// The way the grain runs: along most of the body's edges, level or upright if they nearly are
function longest(edges, normal, at) {
  const ways = [];
  for (const [key, [i, j]] of edges) {
    if (j !== undefined && dot(normal.get(i), normal.get(j)) > FLAT) continue;      // only cuts a face in two
    const [a, b] = key.split(',').map(k => at[k]), l = long(sub(b, a)), d = unit(sub(b, a)), same = ways.find(w => Math.abs(dot(w.d, d)) > 0.94);
    if (same) { same.sum = add(same.sum, d, dot(same.d, d) > 0 ? l : -l); same.long += l; } else ways.push({ d, sum: d.map(v => v * l), long: l });
  }
  if (!ways.length) return [0, 1, 0];
  const best = unit(ways.reduce((m, w) => w.long > m.long * 1.01 ? w : m).sum), axis = best.findIndex(v => Math.abs(v) > 0.94);
  return axis < 0 ? best : [0, 1, 2].map(k => +(k === axis));
}

// The axis a body is turned round: all its corners lie on circles about it, six or more on each, evenly spread
function axisOf(points, body, normal, at) {
  if (points.length < 12) return null;
  const mid = points.reduce((m, p) => add(m, at[p], 1 / points.length), [0, 0, 0]), tries = [[0, 1, 0], [1, 0, 0], [0, 0, 1]], seen = new Map();
  for (const n of normal.values()) { const key = n.map(v => v.toFixed(2)).join(); seen.set(key, { n, many: (seen.get(key)?.many ?? 0) + 1 }); }
  tries.push(...[...seen.values()].sort((a, b) => b.many - a.many).slice(0, 4).map(s => s.n));
  for (const axis of tries) {
    const side = off(Math.abs(axis[1]) < 0.9 ? [0, 1, 0] : [1, 0, 0], axis), up = cross(axis, side), rings = [], where = new Map();
    for (const p of points) {
      const d = sub(at[p], mid), h = dot(d, axis), x = dot(d, side), y = dot(d, up), r = Math.hypot(x, y);
      let ring = rings.find(q => Math.abs(q.h - h) < 0.06 && Math.abs(q.r - r) < 0.06); if (!ring) rings.push(ring = { h, r, turns: [] });
      ring.turns.push(Math.atan2(y, x)); where.set(p, { ring, turn: Math.atan2(y, x) });
    }
    const even = q => { if (q.r < 0.06) return true; const t = [...q.turns].sort((a, b) => a - b), gaps = t.map((v, i) => i ? v - t[i - 1] : v + 2 * Math.PI - t.at(-1)); return t.length > 5 && Math.max(...gaps) < 1.3 * 2 * Math.PI / t.length; };
    if (rings.length > 1 && rings.every(even)) return { where, rings };
  }
  return null;
}

// The sides of a turned body. Gives back the triangles that lie flat across its axis, which are measured as any other flat face
function measureRound(body, faces, at, tile, rim, out, { where, rings }, normal, plain) {
  const steps = new Map(), flat = [], side = [];
  for (const i of body) {
    const on = [...new Set(faces[i].map(k => where.get(k).ring))], [a, b] = on;
    if (on.length !== 2 || Math.abs(a.h - b.h) < 0.35 * Math.abs(a.r - b.r)) { flat.push(i); continue; }
    const key = [rings.indexOf(a), rings.indexOf(b)].sort((x, y) => x - y).join(); let s = steps.get(key); if (!s) steps.set(key, s = { a: rings[+key.split(',')[0]], b: rings[+key.split(',')[1]] });
    side.push([i, s]);
  }
  // Steps of the outline that go on without a sharp bend make one run
  const all = [...steps.values()], way = (s, from) => { const to = s.a === from ? s.b : s.a, l = Math.hypot(to.h - from.h, to.r - from.r); return [(to.h - from.h) / l, (to.r - from.r) / l]; };
  const next = (s, end) => { const o = all.filter(q => q !== s && (q.a === end || q.b === end)); if (o.length !== 1) return null; const [x, y] = way(s, end), [p, q] = way(o[0], end); return -(x * p + y * q) > 0.64 ? o[0] : null; };
  const long_ = s => Math.hypot(s.a.h - s.b.h, s.a.r - s.b.r);
  for (const first of all) {
    if (first.run) continue;
    let s = first, end = s.a, ball = false;
    for (let n; (n = next(s, end)) && (s = n) !== first;) end = s.a === end ? s.b : s.a;      // to one end of the run
    if (next(s, end)) ball = true;      // it comes back to where it began: a ring like a doughnut
    const run = { far: new Map([[end, 0]]), long: 0, r: 0, steps: 0 };
    for (let q = s, from = end; q && !q.run;) { q.run = run; const to = q.a === from ? q.b : q.a; run.long += long_(q); run.far.set(to, run.long); run.r += long_(q) * (q.a.r + q.b.r) / 2; run.steps++; from = to; q = next(q, to); }
    run.r /= run.long; run.ball = ball || [...run.far.keys()].some(r => r.r < 0.06);
    if (ball) run.far.set(end, 0);
  }
  for (const [i, s] of side) {
    const run = s.run, around = 2 * Math.PI * run.r, bare = tile.bare || run.ball;
    if (run.ball && !tile.bare || around < 6 && !tile.bare) { plain(i); continue; }
    const piece = tile.piece?.[0] || 4, turns = Math.max(1, Math.round(around / piece)) * piece / (2 * Math.PI), edge = Math.min(rim, Math.floor((run.long - 1) / 2)), first = where.get(faces[i][0]).turn;
    const along = fitted(run.long, 0, tile.piece?.[1]);
    out[i] = faces[i].map(k => {
      const c = where.get(k), d = run.far.get(c.ring); let turn = c.turn; while (turn - first > Math.PI) turn -= 2 * Math.PI; while (turn - first < -Math.PI) turn += 2 * Math.PI;
      return { uv: [(turn + Math.PI) * turns, along(d)], uv2: [tile.whole ?? tile.at, bare || edge < 1 ? 0 : edge], rim: [FAR, FAR, d, run.long - d] };
    });
  }
  return flat;
}

// The glTF attributes for uv2 and rim. Godot reads TEXCOORD_2 and _3 together as CUSTOM0. Nothing if the surface has none
export function stored({ uv2, rim }, put) {
  if (!uv2.length) return {};
  const half = k => new Float32Array(rim.filter((_, i) => (i % 4 >> 1) === k)), one = data => put(data, 'VEC2', 5126, 34962);
  return { TEXCOORD_1: one(new Float32Array(uv2)), TEXCOORD_2: one(half(0)), TEXCOORD_3: one(half(1)) };
}
