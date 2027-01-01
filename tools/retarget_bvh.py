#!/usr/bin/env python3
"""Bake moves from the CMU motion capture library onto the soldier's and KORI's rig.

Usage: retarget_bvh.py [--only=clip,clip] BVH_DIR model.glb [model.glb ...]

BVH_DIR holds the files named in CLIPS, from https://github.com/una-dinosauria/cmu-mocap (data/013/13_17.bvh and so on).
The models are changed in place: their other clips stay. Run it on both, and again after either is rebuilt.

A strike runs from a third of its length before it lands to two thirds after, stretched to one second, so it lands a third
of the way in: Strike.WindUp should be about half of Strike.Recover. A stance plays there and back, so it loops.
Needs numpy, and retarget.py beside it.
"""
import json, os, struct, sys
import numpy as np
from retarget import ALIGN, Rig, between, inv, load, mul, rot

# name: file, second it lands, seconds before that, degrees the fighter is turned in the capture, mirrored
STRIKES = {
    "box_jab": ("15_13", 46.92, 0.20, -4, True),
    "box_cross": ("13_17", 2.01, 0.24, 4, False),
    "box_hook": ("14_01", 19.90, 0.22, -20, False),
    "box_uppercut": ("17_10", 18.07, 0.27, 15, False),
    "karate_lunge_punch": ("135_06", 5.60, 0.24, -102, False),
    "karate_reverse_punch": ("135_02", 21.07, 0.22, 105, False),
    "karate_front_kick": ("135_04", 3.13, 0.27, -3, False),
    "karate_round_kick": ("135_07", 0.97, 0.30, 2, False),
    "karate_side_kick": ("135_11", 5.07, 0.30, 11, False),
    "karate_block": ("135_10", 3.80, 0.20, 15, True),
}
# name: file, from, to, degrees, mirrored
STANCES = {
    "box_stance": ("15_13", 29.8, 30.55, 15, True),
    "karate_front_stance": ("135_04", 1.2, 2.5, -3, False),
    "karate_back_stance": ("135_10", 15.2, 16.4, -15, False),
    "grapple_stance": ("77_03", 4.75, 5.8, -85, False),
    "bjj_stance": ("77_18", 5.3, 5.95, 183.5, False),
    "lucha_stance": ("77_03", 1.95, 3.2, -85, False),
    "duel_stance": ("77_03", 4.75, 5.8, -155, False),
}
# name: file, from, to, degrees, mirrored. Played once, and the body stays over its own spot and on the ground: the game does the running and the jump
MOVES = {
    "ball_jump_shot": ("124_05", 2.85, 3.85, 70, False),
    "ball_layup": ("124_06", 2.75, 3.75, 10, False),
    # a boxer's slips and ducks, out of sparring alone (DodgeStyle.Boxer)
    "box_slip_left": ("13_18", 14.10, 15.05, 17, False),
    "box_slip_right": ("17_10", 4.62, 5.50, -11, False),
    "box_under_left": ("14_02", 11.98, 12.88, 39, False),
    "box_under_right": ("17_10", 11.74, 12.50, 57, False),
    "box_pull_back": ("17_10", 8.64, 9.44, 48, False),
}
# clip: how much further round to the left and down a part of the body is turned, degrees: eyes on whoever is in front, hands up.
# A third number is how far to the left that part faces, for one that stands side-on: down is down from there
LOOKS = {
    "taekwondo_bounce": {"Neck": (18, -6), "Head": (32, -16)},
    "grapple_stance": {"Neck": (0, -20), "Head": (-2, -38)},
    "bjj_stance": {"Neck": (12, -16), "Head": (24, -30), **{side + part: (0, -40) for side in ("Left", "Right") for part in ("ForeArm", "Hand")}},
    "lucha_stance": {"Neck": (0, -20), "Head": (-2, -38), "Spine2": (0, -8), "LeftArm": (15, -20), "RightArm": (-15, -20),
        **{side + part: (14 if side == "Left" else -14, -75) for side in ("Left", "Right") for part in ("ForeArm", "Hand")}},
    "brawl_stance": {"Head": (12, 0)},
    "duel_stance": {"Spine": (0, -10, 60), "Spine1": (-4, -24, 60), "Spine2": (-8, -30, 60), "Neck": (-34, -34, 64), "Head": (-64, -46, 70)},
}
# name: file, start of a stride, how long the stride takes, degrees, mirrored. Loops over that one stride: the seam is faded over what came before it
GAITS = {
    "walk": ("35_01", 0.375, 1.125, -0.6, False),
    "jog": ("127_08", 0.208, 0.608, 176.9, False),
    # one bounce on the balls of the feet, a boxer's between punches, turned a little further side-on for Taekwondo
    "taekwondo_bounce": ("14_01", 43.55, 0.45, -13, False),
    "brawl_stance": ("56_03", 16.05, 1.6, -18, False),
}
# name: file, take-off, touch-down, degrees, mirrored. The arc is taken out, since the game does the jump
JUMPS = {
    "jump_stride_right": ("127_27", 0.54, 1.04, 180, True),
    "jump_stride_left": ("127_27", 0.54, 1.04, 180, False),
    "jump_up": ("13_39", 1.38, 1.89, 1.5, False),
}
# name: file, touch-down, standing again, degrees, mirrored. Played at the speed it was done
LANDINGS = {
    "land": ("13_39", 1.87, 2.75, -3.9, False),
}
SEAM = 0.12         # seconds a gait takes to fade back into its own start
FPS = 30
KEEP_PATH = 0.3     # of how far the hips travel: ParkourMotor moves the body
BONES = {"Hips": "Hips", "Spine": "LowerBack", "Spine1": "Spine", "Spine2": "Spine1", "Neck": "Neck", "Head": "Head"}
for S in ("Left", "Right"):
    BONES.update({S + b: S + b for b in ("Shoulder", "Arm", "ForeArm", "UpLeg", "Leg", "Foot", "ToeBase")})
    BONES[S + "Hand"] = S + "ForeArm"      # the wrists were barely marked, and a straight one hits better


def axis(k, degrees):
    a = np.radians(np.asarray(degrees, float)) / 2; q = np.zeros(a.shape + (4,)); q[..., k] = np.sin(a); q[..., 3] = np.cos(a)
    return q


class Capture:
    def __init__(self, path):
        lines = open(path).read().split("\n"); self.names, self.parent, self.offset, self.channels, stack = [], [], [], [], []
        for at, line in enumerate(lines):
            w = line.split()
            if not w: continue
            if w[0] in ("ROOT", "JOINT"):
                self.parent.append(stack[-1] if stack else -1); stack.append(len(self.names)); self.names.append(w[1]); self.offset.append(None); self.channels.append([])
            elif w[0] == "End": stack.append(None)
            elif w[0] == "OFFSET" and stack[-1] is not None: self.offset[stack[-1]] = np.array(w[1:4], float)
            elif w[0] == "CHANNELS": self.channels[stack[-1]] = w[2:]
            elif w[0] == "}": stack.pop()
            elif w[0] == "MOTION": break
        self.step = float(lines[at + 2].split()[2])
        self.data = np.array([l.split() for l in lines[at + 3:] if l.strip()], float)
        self.id = {n: i for i, n in enumerate(self.names)}
        self.rest = []
        for i, p in enumerate(self.parent): self.rest.append(self.offset[i] + (self.rest[p] if p >= 0 else 0))

    def pose(self, times):
        at = np.asarray(times) / self.step; lo = np.clip(at.astype(int), 0, len(self.data) - 2); f = (at - lo).clip(0, 1)[:, None]
        a, b = self.data[lo], self.data[lo + 1]; gap = b - a
        d = a + f * np.where(np.abs(gap) > 180, gap - 360 * np.sign(gap), gap)
        R, P, c = [], [], 0
        for i, p in enumerate(self.parent):
            q = np.tile([0., 0, 0, 1], (len(d), 1)); t = np.tile(self.offset[i], (len(d), 1))
            for ch in self.channels[i]:
                k = "XYZ".index(ch[0])
                if ch.endswith("position"): t[:, k] = d[:, c]
                else: q = mul(q, axis(k, d[:, c]))
                c += 1
            R.append(q if p < 0 else mul(R[p], q)); P.append(t if p < 0 else P[p] + rot(R[p], t))
        return R, P


def bake(model, clips):
    j, b = load(model); rig = Rig(j, "mixamorig:"); tr, tp = rig.fk(1); id = rig.id
    j["animations"] = [a for a in j["animations"] if a["name"] not in clips]

    def add(arr, typ):
        while len(b) % 4: b.append(0)
        arr = np.asarray(arr, "<f4")
        j["bufferViews"].append({"buffer": 0, "byteOffset": len(b), "byteLength": arr.nbytes}); b.extend(arr.tobytes())
        a = {"bufferView": len(j["bufferViews"]) - 1, "componentType": 5126, "count": len(arr), "type": typ}
        if typ == "SCALAR": a.update(min=[float(arr.min())], max=[float(arr.max())])
        j["accessors"].append(a); return len(j["accessors"]) - 1

    for name, (cap, source, keys, yaw, mirror, kind) in clips.items():
        loop, gait, jump, planted = (kind == k for k in ("loop", "gait", "jump", "planted")); still = kind == "still" or planted        # planted: turns over a foot that stays
        F = len(source); R, P = cap.pose(source); face = axis(1, -float(yaw)); flip = [1, -1, -1, 1]
        world, height = {}, cap.rest[cap.id["Hips"]][1] - cap.rest[cap.id["LeftToeBase"]][1]
        for bone, sb in BONES.items():
            q = tr[id[bone]][0]
            if mirror: sb = {"L": "Right" + sb[4:], "R": "Left" + sb[5:]}[sb[0]] if sb.startswith(("Left", "Right")) else sb
            if bone in ALIGN:
                ch = BONES[ALIGN[bone]] if not ALIGN[bone].endswith("Hand") else ALIGN[bone]
                if mirror: ch = {"L": "Right" + ch[4:], "R": "Left" + ch[5:]}[ch[0]]
                way = cap.rest[cap.id[ch]] - cap.rest[cap.id[sb]]
                if mirror: way = way * [-1, 1, 1]
                q = mul(between(tp[id[ALIGN[bone]]][0] - tp[id[bone]][0], way), q)
            elif bone.endswith("Hand"):     # straight on from the forearm
                q = mul(between(tp[id[bone]][0] - tp[id[bone[:-4] + "ForeArm"]][0], (cap.rest[cap.id[bone]] - cap.rest[cap.id[bone[:-4] + "ForeArm"]])), q)
            turn = mul(np.tile(face, (F, 1)), R[cap.id[sb]])
            if mirror: turn = turn * flip
            if bone in LOOKS.get(name, {}):
                left, down, side = (*LOOKS[name][bone], 0)[:3]
                turn = mul(np.tile(mul(mul(axis(1, left + side), axis(0, down)), axis(1, -side)), (F, 1)), turn)
            world[id[bone]] = mul(turn, np.tile(q, (F, 1)))
        # The hips over the body, with a little of their travel, and as high as the lower foot asks for
        scale = tp[id["Hips"]][0][1] / height
        hips = rot(np.tile(face, (F, 1)), P[cap.id["Hips"]]) * scale
        if mirror: hips = hips * [-1, 1, 1]
        away = hips - (hips.mean(0) if loop else hips[0]); keep = 1 if planted else 0 if still or jump else KEEP_PATH
        if gait:    # what is left once the steady part of the run is out of it is the sway
            keep, seam = 1, F - len(keys); steady = (hips[-1] - hips[seam]) / (F - 1 - seam); away = hips - np.arange(F)[:, None] * steady; away = away - away[seam:].mean(0)
        hips = np.stack([away[:, 0] * keep, hips[:, 1], away[:, 2] * keep], 1)
        hips[:, [0, 2]] += tp[id["Hips"]][0][[0, 2]]
        local, cur = {}, {}
        for i in rig.order:
            p = rig.parent.get(i); pr = cur[p] if p is not None else np.tile([0., 0, 0, 1], (F, 1))
            if i in world:
                local[i] = mul(inv(pr), world[i]); cur[i] = world[i]
                for f in range(1, F):
                    if local[i][f] @ local[i][f - 1] < 0: local[i][f] *= -1
            else: cur[i] = mul(pr, np.tile(rig.n[i].get("rotation", [0, 0, 0, 1]), (F, 1)))
        _, at = rig.fk(F, local, {id["Hips"]: hips - (tp[id["Hips"]][0] - np.array(rig.n[id["Hips"]]["translation"]))})
        drop = np.min([at[id[s + n]][:, 1] - tp[id[s + n]][0][1] for s in ("Left", "Right") for n in ("Foot", "ToeBase")], 0)
        if jump: hips[:, 1] = np.linspace(hips[0, 1] - drop[0], hips[-1, 1] - drop[-1], F)
        else: hips[:, 1] -= drop if still else np.percentile(drop, 15) if gait else np.median(drop)
        if gait:    # the end of the stride fades into what led up to its start, so the last frame is the first
            into = np.linspace(0, 1, seam + 1)[:, None]; into = into * into * (3 - 2 * into)
            def close(a, turn=False):
                a = a.copy(); end, start = a[-seam - 1:], a[:seam + 1]
                if turn: start = np.where((end * start).sum(1, keepdims=True) < 0, -start, start)
                mix = end * (1 - into) + start * into; a[-seam - 1:] = mix / np.linalg.norm(mix, axis=1, keepdims=True) if turn else mix
                return a[seam:]
            hips = close(hips); local = {i: close(q, True) for i, q in local.items()}
        hips -= tp[id["Hips"]][0] - np.array(rig.n[id["Hips"]]["translation"])

        tin, samplers, channels = add(keys, "SCALAR"), [], []
        for node, path, arr, typ in [(i, "rotation", q, "VEC4") for i, q in local.items()] + [(id["Hips"], "translation", hips, "VEC3")]:
            samplers.append({"input": tin, "output": add(arr, typ), "interpolation": "LINEAR"})
            channels.append({"sampler": len(samplers) - 1, "target": {"node": node, "path": path}})
        j["animations"].append({"name": name, "samplers": samplers, "channels": channels})
    compact(j, b, model)


# Written without what replaced clips left behind
def compact(j, b, out):
    used = sorted({i for a in j["animations"] for s in a["samplers"] for i in (s["input"], s["output"])}
        | {i for m in j["meshes"] for p in m["primitives"] for i in (*p["attributes"].values(), *([p["indices"]] if "indices" in p else []), *(i for t in p.get("targets", []) for i in t.values()))}
        | {s["inverseBindMatrices"] for s in j.get("skins", []) if "inverseBindMatrices" in s})
    new = {old: i for i, old in enumerate(used)}; j["accessors"] = [j["accessors"][i] for i in used]
    for a in j["animations"]:
        for s in a["samplers"]: s["input"], s["output"] = new[s["input"]], new[s["output"]]
    for m in j["meshes"]:
        for p in m["primitives"]:
            p["attributes"] = {k: new[i] for k, i in p["attributes"].items()}
            if "indices" in p: p["indices"] = new[p["indices"]]
            if "targets" in p: p["targets"] = [{k: new[i] for k, i in t.items()} for t in p["targets"]]
    for s in j.get("skins", []):
        if "inverseBindMatrices" in s: s["inverseBindMatrices"] = new[s["inverseBindMatrices"]]
    views = sorted({a["bufferView"] for a in j["accessors"]} | {i["bufferView"] for i in j.get("images", []) if "bufferView" in i})
    data, kept = bytearray(), []
    for v in (j["bufferViews"][i] for i in views):
        while len(data) % 4: data.append(0)
        at = v.get("byteOffset", 0); kept.append({**v, "byteOffset": len(data)}); data.extend(b[at:at + v["byteLength"]])
    move = {old: i for i, old in enumerate(views)}
    for x in j["accessors"] + [i for i in j.get("images", []) if "bufferView" in i]: x["bufferView"] = move[x["bufferView"]]
    while len(data) % 4: data.append(0)
    j["bufferViews"] = kept; j["buffers"] = [{"byteLength": len(data)}]
    js = json.dumps(j, separators=(",", ":")).encode(); js += b" " * (-len(js) % 4)
    with open(out, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(js) + len(data)) + struct.pack("<I4s", len(js), b"JSON") + js + struct.pack("<I4s", len(data), b"BIN\0") + data)


if __name__ == "__main__":
    only = sys.argv.pop(1)[7:] if sys.argv[1].startswith("--only=") else ""
    folder, *models = sys.argv[1:]; caps, clips = {}, {}
    def cap(name): return caps.setdefault(name, None) or caps.__setitem__(name, Capture(os.path.join(folder, name + ".bvh"))) or caps[name]
    keys = np.linspace(0, 1, FPS + 1)
    if only:
        for table in (STRIKES, STANCES, MOVES, GAITS, JUMPS, LANDINGS):
            for name in [n for n in table if n not in only.split(",")]: del table[name]
    for name, (file, lands, before, yaw, mirror) in STRIKES.items(): clips[name] = (cap(file), lands - before + keys * before * 3, keys, yaw, mirror, "strike")
    for name, (file, start, end, yaw, mirror) in STANCES.items():
        n = round((end - start) * FPS); ease = (1 - np.cos(np.linspace(0, 2 * np.pi, 2 * n + 1))) / 2
        clips[name] = (cap(file), start + ease * (end - start), np.arange(2 * n + 1) / FPS, yaw, mirror, "loop")
    for name, (file, start, end, yaw, mirror) in MOVES.items(): clips[name] = (cap(file), start + keys * (end - start), keys, yaw, mirror, "still")
    for name, (file, start, stride, yaw, mirror) in GAITS.items():
        n = round(stride * FPS * 2); step = stride / n; seam = round(SEAM / step)     # twice as many frames: feet at a run are quick
        clips[name] = (cap(file), start + np.arange(-seam, n + 1) * step, np.arange(n + 1) * step, yaw, mirror, "gait")
    for name, (file, start, end, yaw, mirror) in JUMPS.items(): clips[name] = (cap(file), start + keys * (end - start), keys, yaw, mirror, "jump")
    for name, (file, start, end, yaw, mirror) in LANDINGS.items():
        n = round((end - start) * FPS); clips[name] = (cap(file), np.linspace(start, end, n + 1), np.linspace(0, end - start, n + 1), yaw, mirror, "still")
    for model in models: bake(model, clips); print(model, os.path.getsize(model))
