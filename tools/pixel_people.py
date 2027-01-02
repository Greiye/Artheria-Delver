#!/usr/bin/env python3
"""People and animals in pixels: tools/pixel_people.py, needs Pillow and numpy. Takes the painted pictures inside their models down to a quarter
or half the size, in few shades, and has them drawn without smoothing. Pictures already that small are left alone, so it can be run again after a
model has been made anew. Then: godot --headless --import, tools/town/people.gd for the townspeople, and --import once more."""
import io
import json
import struct
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SHARP = {"magFilter": 9728, "minFilter": 9984}                              # nearest, with mipmaps
KORI = {"face": (0, 0, 81, 88), "hair": (132, 90, 236, 143)}                # in small pixels: finer shades there than on cloth
# Model: (picture's name, how many pixels become one, what is on it)
MODELS = {
    "demo/models/kori.glb": [(None, 4, KORI | {"coat": [(162, 0, 238, 91), (0, 91, 76, 181)]})],
    "demo/models/kori_fitted.glb": [(None, 4, KORI | {"hair": (79, 116, 184, 169)})],
    "demo/models/soldier.glb": [("BodyTexture", 4, {"least": 0.375}), ("HeadTexture", 2, {"mask": (0, 0, 128, 128)}), ("BootsAndSkinTexture", 2, {"skin": (58, 78, 128, 128)})],
    "demo/chapter1/company/dog.glb": [("Dog", 4, {"gaps": True})],
    "demo/underwater/models/mermaid.glb": [("MermaidHead", 4, KORI), ("MermaidScales", 2, {})],
}


def top(c): return c.max(axis=-1)


def shrink(big, by, gaps):
    """The mean of each block. Where the picture has empty black between its pieces, only of what is painted, and that spreads into the gap."""
    h, w = big.shape[0] // by, big.shape[1] // by
    full = (top(big) > 0.03).astype(float) if gaps else np.ones(big.shape[:2])
    blocks = lambda a: a.reshape(h, by, w, by, -1).sum(axis=(1, 3))
    much = blocks(full[..., None])
    small, there = blocks(big * full[..., None]) / np.maximum(much, 1), much[..., 0] > 0
    for _ in range(4 if gaps else 0):
        near, count = np.zeros_like(small), np.zeros((h, w, 1))
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            at = np.roll(there, (dy, dx), (0, 1))[..., None]
            near += np.roll(small, (dy, dx), (0, 1)) * at
            count += at
        new = ~there & (count[..., 0] > 0)
        small[new] = (near / np.maximum(count, 1))[new]
        there |= new
    return small


def smooth(light, reach=2, alike=0.12):
    """So that a step has a clean edge, but not over the edge of another colour."""
    pad, h, w = np.pad(light, reach, mode="edge"), *light.shape
    near, much = np.zeros_like(light), np.zeros_like(light)
    for dy in range(2 * reach + 1):
        for dx in range(2 * reach + 1):
            other = pad[dy:dy + h, dx:dx + w]
            ok = abs(other - light) < alike
            near += other * ok
            much += ok
    return near / much


def paint(image, by, what):
    c = shrink(np.asarray(image.convert("RGB"), float) / 255, by, what.get("gaps"))
    was, kori = top(c), "face" in what
    soft = smooth(was)
    to = np.round(soft * 8) / 8                                             # cloth and fur
    if kori: to = np.where(soft > 0.9, 0.95, np.where(soft > 0.82, 0.84, np.where(soft > 0.5, 0.7, to)))     # Kori's white cloth, to be dyed
    to = np.maximum(to, what.get("least", 0))                               # no black holes between the legs: the light makes that shade
    for x0, y0, x1, y1 in what.get("coat", []):                             # its lapels and pockets are only a little darker than the rest
        to[y0:y1, x0:x1] = np.round(smooth(was[y0:y1, x0:x1], 1, 0.035) * 22) / 22
    cool = np.zeros_like(was)
    def part(name):
        x0, y0, x1, y1 = what.get(name, (0, 0, 0, 0))
        return slice(y0, y1), slice(x0, x1)
    at = part("face")
    to[at] = np.round(was[at] * 14) / 14
    at = part("hair")
    to[at] = np.round(np.clip((was[at] - 0.68) * 1.9 + 0.68, 0, 1) * 11) / 11
    cool[at] = (to[at] - 0.68) * 0.06
    out = c * (to / np.maximum(was, 0.001))[..., None] + cool[..., None] * (1, 0, -1)          # hair: warm in the light, cool in the shade
    if "skin" in what: out[part("skin")] = c[part("skin")].mean(axis=(0, 1))
    if "mask" in what:
        # The knitted mask is one dark colour with a hem round the eye and the mouth, which keep what is painted there
        bare = (was > 0.25) & (np.arange(c.shape[1]) < 34)
        hem = bare.copy()
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)): hem |= np.roll(bare, (dy, dx), (0, 1))
        hem[:, -1] = False                                                 # np.roll goes round
        row = np.arange(c.shape[0])[:, None] % 6 == 0
        out = np.where(row[..., None], (0.085, 0.085, 0.1), np.full_like(c, 1) * (0.105, 0.105, 0.12))
        out[hem] = (0.045, 0.045, 0.055)
        out[bare] = (c * (np.round(was * 12) / 12 / np.maximum(was, 0.001))[..., None])[bare]
    return Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8))


for name, pictures in MODELS.items():
    path = ROOT / name
    data = path.read_bytes()
    size = struct.unpack("<I", data[12:16])[0]
    model, blob = json.loads(data[20:20 + size]), data[28 + size:]
    parts = [blob[v.get("byteOffset", 0):v.get("byteOffset", 0) + v["byteLength"]] for v in model["bufferViews"]]
    if model["samplers"] == [SHARP]: continue
    for of, by, what in pictures:
        image = next(i for i in model["images"] if of is None or i["name"] == of)
        file = io.BytesIO()
        paint(Image.open(io.BytesIO(parts[image["bufferView"]])), by, what).save(file, "PNG", optimize=True)
        parts[image["bufferView"]] = file.getvalue()
        beside = path.with_name(f"{path.stem}_{of or 0}.png")               # Godot takes it out of the model, and looks there first
        beside.write_bytes(file.getvalue())
        rules = beside.with_name(beside.name + ".import")
        rules.write_text(rules.read_text().replace("compress/mode=2", "compress/mode=0"))
    model["samplers"] = [SHARP]
    for texture in model["textures"]: texture["sampler"] = 0
    blob = b""
    for view, part in zip(model["bufferViews"], parts):
        view["byteOffset"], view["byteLength"] = len(blob), len(part)
        blob += part + b"\0" * (-len(part) % 4)
    model["buffers"][0]["byteLength"] = len(blob)
    text = json.dumps(model, separators=(",", ":")).encode()
    text += b" " * (-len(text) % 4)
    body = struct.pack("<I4s", len(text), b"JSON") + text + struct.pack("<I4s", len(blob), b"BIN\0") + blob
    path.write_bytes(struct.pack("<4sII", b"glTF", 2, 12 + len(body)) + body)
    print(name, len(data) // 1024, "->", path.stat().st_size // 1024, "KB")
