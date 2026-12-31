#!/usr/bin/env python3
"""Turn optical captures of a kick (C3D, Plug-In Gait markers) into the table that a steered kick follows.

Usage: kick_capture.py DATA_DIR addons/parkour_classes/taekwondo/RoundCapture.Data.cs

DATA_DIR holds the folder B0367 out of B0367.zip, https://doi.org/10.6084/m9.figshare.12925757 (CC0): one of the 37 karate
athletes of Szczesna, Blaszczyszyn and Pawlyta, https://doi.org/10.1038/s41597-021-00801-5. Needs numpy and ezc3d.
Every kick is lined up on the frame the shield stops the foot, turned so that the target is straight ahead, and averaged with its like.
"""
import os, sys
import ezc3d
import numpy as np

SESSION = "B0367/2017-01-31-B0367-S{0}/2017-01-31-B0367-S{0}-E02-T{1}.c3d"      # S03 the middle kick, S04 the high one, E02 at a shield
KICKS = {"Middle": ("03", {"01": (1.85, 3.46, 5.27), "02": (2.21, 4.12, 6.00)}), "High": ("04", {"01": (1.82, 4.05, 6.17), "02": (2.08, 3.90, 5.62)})}
BEFORE, AFTER, STEP = 0.15, 0.05, 0.01      # seconds round the hit, which is the swing
THIGH, SHIN = 0.42, 0.43                    # KickPath's leg


def capture(path):
    c = ezc3d.c3d(path); points = c["data"]["points"][:3] / 1000; t = np.arange(points.shape[2]); out = {}
    for i, name in enumerate(c["parameters"]["POINT"]["LABELS"]["value"]):
        p = points[:, i].T; ok = np.isfinite(p).all(1) & (np.abs(p).sum(1) > 1e-6)
        if ok.sum() > 2: out[name.split(":")[-1]] = np.stack([np.interp(t, t[ok], p[ok, k]) for k in range(3)], 1)
    return out, c["header"]["points"]["frame_rate"]


def unit(v): return v / np.linalg.norm(v, axis=-1, keepdims=True)


def frame(right, up):       # columns: right, up, back, as Godot has it
    x = unit(right); z = unit(np.cross(x, up)); return np.stack([x, np.cross(z, x), z], -1)


def nearest(m):             # the rotation closest to a mean of rotations
    u, _, v = np.linalg.svd(m); return u @ np.diag([1, 1, np.linalg.det(u @ v)]) @ v


def quat(m):
    w = np.sqrt(max(0, 1 + np.trace(m))) / 2
    if w > 0.1: return np.array([m[2, 1] - m[1, 2], m[0, 2] - m[2, 0], m[1, 0] - m[0, 1], 4 * w * w]) / (4 * w)
    i = int(np.argmax(np.diag(m))); j, k = (i + 1) % 3, (i + 2) % 3; s = np.sqrt(1 + m[i, i] - m[j, j] - m[k, k]) * 2; q = np.zeros(4)
    q[i], q[j], q[k], q[3] = s / 4, (m[j, i] + m[i, j]) / s, (m[k, i] + m[i, k]) / s, (m[k, j] - m[j, k]) / s
    return q


def kick(m, rate, peak):
    hip, knee, ankle, stands = m["RHJC"], m["RKJC"], m["RAJC"], m["LAJC"]
    speed = np.linalg.norm(np.gradient(ankle, 1 / rate, axis=0), axis=1); i = int(peak * rate)
    fastest = max(range(max(0, i - 60), min(len(speed), i + 40)), key=lambda k: speed[k])
    hit = fastest + int(np.argmin(np.gradient(speed)[fastest:fastest + 14]))
    ahead = unit((ankle[hit] - stands[hit]) * [1, 1, 0]); world = np.array([np.cross(ahead, [0, 0, 1]), [0, 0, 1], -ahead])
    at = (hit + np.arange(-BEFORE, AFTER + 1e-6, STEP) * rate).round().astype(int)
    leg = np.median(np.linalg.norm(hip - knee, axis=1) + np.linalg.norm(knee - ankle, axis=1)); scale = (THIGH + SHIN) / leg
    turn = lambda v: v @ world.T
    middle = lambda *names: np.mean([m[n] for n in names], 0)
    front, back = middle("LASI", "RASI"), middle("LPSI", "RPSI"); hips = middle("LHJC", "RHJC")
    pelvis = frame(turn(m["RASI"] - m["LASI"]), np.cross(turn(m["RASI"] - m["LASI"]), turn(front - back)))
    chest = frame(turn(m["RSHO"] - m["LSHO"]), turn(middle("C7", "CLAV") - hips))
    # How they stand before it is upright
    level = lambda b: b @ np.linalg.inv(tilt(nearest(b[:int(rate * 0.3)].mean(0))))
    where = turn(hip - stands * [1, 1, 0]) * scale
    return where[at], unit(turn(knee - hip))[at], unit(turn(ankle - knee))[at], level(pelvis)[at], level(chest)[at]


def tilt(b):                # b without its turn about the vertical, seen from itself
    back = unit(b[:, 2] * [1, 0, 1]); flat = np.stack([np.cross([0, 1, 0], back), [0, 1, 0], back], -1); return flat.T @ b


def main(folder, out):
    text = ["// Made by tools/kick_capture.py out of public domain captures (CC0). Don't edit it by hand.", "namespace ParkourClasses;", "", "public static partial class RoundCapture", "{",
            f"    public const float HitsAt = {BEFORE / (BEFORE + AFTER):.3f}f;      // of the swing", "    private const int Wide = 17;       // hip x y z, thigh x y z, shin x y z, pelvis quaternion, chest quaternion"]
    for name, (session, takes) in KICKS.items():
        all_ = []
        for take, peaks in takes.items():
            m, rate = capture(os.path.join(folder, SESSION.format(session, take))); all_ += [kick(m, rate, p) for p in peaks]
        hip, thigh, shin = np.mean([k[0] for k in all_], 0), unit(np.mean([k[1] for k in all_], 0)), unit(np.mean([k[2] for k in all_], 0))
        turns = [[quat(nearest(m)) for m in np.mean([k[i] for k in all_], 0)] for i in (3, 4)]
        for t in turns:
            for i in range(1, len(t)):
                if t[i] @ t[i - 1] < 0: t[i] = -t[i]
        rows = np.concatenate([hip, thigh, shin, *turns], 1)
        text += [f"    private static readonly float[] {name} =", "    ["] + ["        " + ", ".join(f"{v:.3f}f" for v in r) + "," for r in rows] + ["    ];"]
        print(name, len(all_), "kicks, foot at the hit", (hip + thigh * THIGH + shin * SHIN)[int(round(BEFORE / STEP))].round(2))
    open(out, "w").write("\n".join(text + ["}", ""]))


if __name__ == "__main__": main(*sys.argv[1:])
