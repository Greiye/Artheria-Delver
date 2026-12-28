#!/usr/bin/env python3
"""Merge best curve per punch type across mocap output dirs.

Score = confidence + full-body tracking quality (mean leg/head visibility),
so a clean full-body example beats a slightly cleaner arm-only one. Each
exported curve records its source dir in "source".
Usage: merge_curves.py OUT.json DIR1 DIR2 ...
"""
import json, os, sys


def score(curve):
    def mean(name):
        v = curve.get(name) or [0]
        return sum(v) / len(v)
    body = (mean("left_leg_vis") + mean("right_leg_vis")) / 2 * 0.25 \
        + mean("head_vis") * 0.1
    # Build-up quality: extension gained windup -> peak. A hook already
    # extended at windup has no anticipation, however clean the tracking.
    ext, t = curve.get("extension") or [0], curve.get("t") or [0]
    def at(x):
        for i in range(1, len(t)):
            if x <= t[i]:
                f = (x - t[i - 1]) / max(1e-4, t[i] - t[i - 1])
                return ext[i - 1] + (ext[min(i, len(ext) - 1)] - ext[i - 1]) * f
        return ext[-1]
    pullback = at(curve.get("peak_t", 0.5)) - at(curve.get("windup_t", 0.25))
    return curve.get("confidence", 0) + body + 0.4 * min(max(pullback, 0), 0.8)


def main():
    out, dirs = sys.argv[1], sys.argv[2:]
    best = {}
    for d in dirs:
        with open(os.path.join(d, "curves.json")) as fh:
            curves = json.load(fh)
        for key, curve in curves.items():
            curve = dict(curve, source=os.path.basename(os.path.normpath(d)))
            if key not in best or score(curve) > score(best[key]):
                best[key] = curve
    with open(out, "w") as fh:
        json.dump(best, fh, indent=1)
    for key in sorted(best):
        c = best[key]
        print(f"{key}: source={c['source']} peak={c.get('source_peak_t')} "
              f"conf={c.get('confidence')} score={score(c):.3f}")


if __name__ == "__main__":
    main()
