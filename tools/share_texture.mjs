// Takes the picture out of .glb files that each carry the same one, so that they share a file beside them: one texture on the graphics card.
// Run: node tools/share_texture.mjs <picture name> <glb>..., then godot --headless --path . --import
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';

const [name, ...files] = process.argv.slice(2), hash = b => createHash('md5').update(b).digest('hex');
for (const file of files) {
  const b = readFileSync(file), n = b.readUInt32LE(12), g = JSON.parse(b.subarray(20, 20 + n)), bin = b.subarray(28 + n);
  if (g.images?.length !== 1 || g.images[0].bufferView == null) { console.log(file, 'has no single picture inside'); continue; }
  const gone = g.images[0].bufferView, part = v => bin.subarray(v.byteOffset ?? 0, (v.byteOffset ?? 0) + v.byteLength), picture = part(g.bufferViews[gone]), beside = join(dirname(file), name);
  if (!existsSync(beside)) writeFileSync(beside, picture);
  else if (hash(readFileSync(beside)) !== hash(picture)) throw new Error(`${file} has another picture than ${beside}`);
  const parts = []; let at = 0;
  g.bufferViews = g.bufferViews.filter((v, i) => {
    if (i === gone) return false;
    const data = part(v), pad = -data.length & 3; parts.push(data, Buffer.alloc(pad)); v.byteOffset = at; at += data.length + pad;
    return true;
  });
  for (const a of g.accessors) if (a.bufferView > gone) a.bufferView--;
  g.images = [{ uri: name }]; g.buffers = [{ byteLength: at }];
  let json = Buffer.from(JSON.stringify(g)); json = Buffer.concat([json, Buffer.alloc(-json.length & 3, ' ')]);
  const head = Buffer.alloc(20), mid = Buffer.alloc(8);
  head.write('glTF'); head.writeUInt32LE(2, 4); head.writeUInt32LE(28 + json.length + at, 8); head.writeUInt32LE(json.length, 12); head.write('JSON', 16);
  mid.writeUInt32LE(at); mid.write('BIN\0', 4);
  writeFileSync(file, Buffer.concat([head, json, mid, ...parts]));
  console.log(file, b.length, 'to', 28 + json.length + at, 'bytes');
}
