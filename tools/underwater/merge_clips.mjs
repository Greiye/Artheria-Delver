// Puts clips that came in files of their own into one model, by the names of the bones. Clips are first read out of their compression.
// Run: node merge_clips.mjs model.glb out.glb name=clip.glb ...     (npm i @gltf-transform/core @gltf-transform/extensions meshoptimizer)
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { MeshoptDecoder } from 'meshoptimizer';
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
const [model, out, ...clips] = process.argv.slice(2);
const doc = await io.read(model), root = doc.getRoot(), buffer = root.listBuffers()[0];
const bones = new Map(root.listNodes().map(n => [n.getName(), n]));
const plain = a => {
  const k = a.getElementSize(), v = new Float32Array(a.getCount() * k), e = [];
  for (let i = 0; i < a.getCount(); i++) { a.getElement(i, e); v.set(e, i * k); }
  return doc.createAccessor().setType(a.getType()).setArray(v).setBuffer(buffer);
};
for (const spec of clips) {
  const [name, file] = spec.split('='), clip = (await io.read(file)).getRoot().listAnimations()[0], to = doc.createAnimation(name);
  for (const c of clip.listChannels()) {
    const bone = bones.get(c.getTargetNode().getName());
    if (!bone || c.getTargetPath() === 'scale') continue;
    const s = c.getSampler(), sampler = doc.createAnimationSampler().setInput(plain(s.getInput())).setOutput(plain(s.getOutput())).setInterpolation(s.getInterpolation());
    to.addSampler(sampler).addChannel(doc.createAnimationChannel().setTargetNode(bone).setTargetPath(c.getTargetPath()).setSampler(sampler));
  }
}
await io.write(out, doc);
