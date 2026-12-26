#!/usr/bin/env python3
"""Boxing mocap pipeline: video -> pose landmarks -> punch segments -> keyframe curves.

Free tools only: MediaPipe PoseLandmarker (tasks API) + OpenCV + numpy.
Setup (once):
    python3 -m venv ~/.venv-mocap
    ~/.venv-mocap/bin/pip install mediapipe opencv-python-headless numpy
    curl -L -o tools/mocap/pose_landmarker_full.task \
      https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_full/float16/1/pose_landmarker_full.task

Usage:
    mocap_boxing.py VIDEO.mp4 [--out DIR] [--model PATH] [--overlay] [--stride N]

Outputs in DIR (default: <video-stem>_mocap/ next to the video):
    landmarks.json  per-frame shoulder/elbow/wrist/hip/nose, image+world coords, visibility
    punches.json    segmented punches (type, side, start/peak/end, confidence, features)
    curves.json     cleaned normalized keyframe curves, best example per punch type + guard bounce
    report.json     detection rate, counts, warnings
    overlay.mp4     (with --overlay) skeleton drawn on source, punch labels

Honesty rules: frames with no detection are recorded as null, never invented.
Low-visibility landmarks are kept with their visibility score; segmentation
requires mean wrist visibility >= 0.5 across the punch. Single low camera +
bag occlusion means legs/depth are unreliable: curves use arm extension,
wrist height/lateral, elbow angle, torso twist and hip bounce only.
"""
import argparse, json, math, os, sys
import numpy as np

JOINTS = {  # MediaPipe Pose landmark indices
    "nose": 0, "left_shoulder": 11, "right_shoulder": 12,
    "left_elbow": 13, "right_elbow": 14, "left_wrist": 15, "right_wrist": 16,
    "left_hip": 23, "right_hip": 24, "left_knee": 25, "right_knee": 26,
    "left_ankle": 27, "right_ankle": 28,
}
SIDES = ("left", "right")


def extract(video, model, stride=1):
    import cv2
    import mediapipe as mp
    from mediapipe.tasks import python as mp_tasks
    from mediapipe.tasks.python import vision

    cap = cv2.VideoCapture(video)
    if not cap.isOpened():
        raise SystemExit(f"cannot open {video}")
    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    total = int(cap.get(cv2.CAP_PROP_FRAME_COUNT))
    opts = vision.PoseLandmarkerOptions(
        base_options=mp_tasks.BaseOptions(model_asset_path=model),
        running_mode=vision.RunningMode.VIDEO,
        min_pose_detection_confidence=0.4, min_tracking_confidence=0.4)
    frames, idx = [], 0
    with vision.PoseLandmarker.create_from_options(opts) as lm:
        while True:
            ok, frame = cap.read()
            if not ok:
                break
            if idx % stride == 0:
                rgb = cv2.cvtColor(frame, cv2.COLOR_BGR2RGB)
                img = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)
                res = lm.detect_for_video(img, int(idx * 1000 / fps))
                rec = {"frame": idx, "t": round(idx / fps, 4), "joints": None}
                if res.pose_landmarks:
                    img_lm, world_lm = res.pose_landmarks[0], res.pose_world_landmarks[0]
                    rec["joints"] = {}
                    for name, i in JOINTS.items():
                        a, w = img_lm[i], world_lm[i]
                        rec["joints"][name] = {
                            "x": round(a.x, 4), "y": round(a.y, 4), "z": round(a.z, 4),
                            "vis": round(a.visibility, 3),
                            "wx": round(w.x, 4), "wy": round(w.y, 4), "wz": round(w.z, 4)}
                frames.append(rec)
            idx += 1
    cap.release()
    return frames, fps / stride, total


def series(frames, joint, key="wx"):
    out = np.full(len(frames), np.nan)
    for i, f in enumerate(frames):
        if f["joints"]:
            out[i] = f["joints"][joint][key]
    return out


def fill_smooth(a, win=5):
    """Interpolate NaN gaps (marked by caller via detection rate), then moving-average."""
    idx = np.arange(len(a)); good = ~np.isnan(a)
    if good.sum() < 2:
        return np.zeros_like(a)
    a = np.interp(idx, idx[good], a[good])
    if win > 1:
        k = np.ones(win) / win
        a = np.convolve(np.pad(a, win // 2, mode="edge"), k, mode="valid")[:len(a)]
    return a


def features(frames, fps):
    """Per-frame biomechanics in world coords (metres, hip-centred by MediaPipe)."""
    P = {j: np.stack([fill_smooth(series(frames, j, k)) for k in ("wx", "wy", "wz")], 1)
         for j in JOINTS}
    vis = {j: fill_smooth(series(frames, j, "vis"), 3) for j in JOINTS}
    torso = np.linalg.norm((P["left_shoulder"] + P["right_shoulder"]) / 2
                           - (P["left_hip"] + P["right_hip"]) / 2, axis=1)
    torso = np.maximum(torso, 0.2)
    feat = {"torso": torso, "P": P, "vis": vis}
    for s in SIDES:
        sh, el, wr = P[f"{s}_shoulder"], P[f"{s}_elbow"], P[f"{s}_wrist"]
        feat[f"{s}_ext"] = np.linalg.norm(wr - sh, axis=1) / torso          # arm extension / torso
        feat[f"{s}_height"] = (sh[:, 1] - wr[:, 1]) / torso                  # + = wrist above shoulder (y down)
        mid = (P["left_shoulder"] + P["right_shoulder"]) / 2
        feat[f"{s}_lateral"] = (wr[:, 0] - mid[:, 0]) / torso
        feat[f"{s}_forward"] = -(wr[:, 2] - sh[:, 2]) / torso                # + = toward camera/bag
        v1, v2 = sh - el, wr - el
        cosang = np.einsum("ij,ij->i", v1, v2) / (np.linalg.norm(v1, axis=1) * np.linalg.norm(v2, axis=1) + 1e-9)
        feat[f"{s}_elbow"] = np.degrees(np.arccos(np.clip(cosang, -1, 1)))  # 180 = straight
        feat[f"{s}_speed"] = np.gradient(np.linalg.norm(wr, axis=1)) * fps / torso
        feat[f"{s}_wrist_speed"] = np.linalg.norm(np.gradient(wr, axis=0), axis=1) * fps / torso
    sh_line = P["left_shoulder"] - P["right_shoulder"]
    feat["twist"] = np.degrees(np.arctan2(sh_line[:, 2], sh_line[:, 0]))     # shoulder-line yaw
    feat["hip_y"] = (P["left_hip"][:, 1] + P["right_hip"][:, 1]) / 2
    feat["bounce"] = -(feat["hip_y"] - fill_smooth(feat["hip_y"], int(fps) | 1)) / torso
    return feat


def segment(frames, fps, feat):
    """Punch = local peak of arm extension with fast wrist, then retracts."""
    punches = []
    min_gap = int(0.28 * fps)
    for s in SIDES:
        ext, spd, vis = feat[f"{s}_ext"], feat[f"{s}_wrist_speed"], feat[f"{s}_wrist".replace("wrist", "wrist")] if False else feat["vis"][f"{s}_wrist"]
        peaks = []
        for i in range(2, len(ext) - 2):
            if ext[i] >= ext[i-1] and ext[i] >= ext[i+1] and ext[i] > 0.85 and spd[max(0, i-3):i+1].max() > 1.2:
                if peaks and i - peaks[-1] < min_gap:
                    if ext[i] > ext[peaks[-1]]:
                        peaks[-1] = i
                else:
                    peaks.append(i)
        for pk in peaks:
            lo = pk
            while lo > 0 and ext[lo-1] < ext[lo] + 0.02 and pk - lo < fps * 0.6:
                lo -= 1
            hi = pk
            while hi < len(ext) - 1 and ext[hi+1] < ext[hi] + 0.02 and hi - pk < fps * 0.8:
                hi += 1
            if hi - lo < 4:
                continue
            mean_vis = float(vis[lo:hi+1].mean())
            if mean_vis < 0.5:
                continue
            lat = feat[f"{s}_lateral"]; hgt = feat[f"{s}_height"]; fwd = feat[f"{s}_forward"]
            arc = abs(lat[pk] - lat[lo])           # sideways travel into the peak
            rise = hgt[pk] - hgt[lo]               # upward travel
            reach = fwd[pk] - fwd[lo]
            elbow = float(feat[f"{s}_elbow"][pk])
            if rise > 0.45 and hgt[pk] > -0.1:
                kind = "uppercut"
            elif arc > 0.38 and elbow < 140:
                kind = "hook"
            elif s == "left":
                kind = "jab"
            else:
                kind = "cross"
            body = bool(hgt[pk] < -0.55)
            punches.append({
                "type": kind, "side": s, "body": body,
                "start": round(lo / fps, 3), "peak": round(pk / fps, 3), "end": round(hi / fps, 3),
                "duration": round((hi - lo) / fps, 3),
                "confidence": round(min(1.0, mean_vis * (0.6 + 0.4 * min(1.0, ext[pk] / 1.4))), 3),
                "features": {"extension": round(float(ext[pk]), 3), "elbow_deg": round(elbow, 1),
                             "arc": round(float(arc), 3), "rise": round(float(rise), 3),
                             "reach": round(float(reach), 3), "wrist_vis": round(mean_vis, 3),
                             "peak_speed": round(float(spd[lo:hi+1].max()), 2)},
                "_lo": lo, "_pk": pk, "_hi": hi})
    punches.sort(key=lambda p: p["peak"])
    # De-dupe same-instant both-hands (tracking swap): keep higher confidence
    out = []
    for p in punches:
        if out and abs(p["peak"] - out[-1]["peak"]) < 0.12:
            if p["confidence"] > out[-1]["confidence"]:
                out[-1] = p
        else:
            out.append(p)
    return out


def curve_for(punch, fps, feat, keys=13):
    lo, hi, s = punch["_lo"], punch["_hi"], punch["side"]
    ts = np.linspace(0, 1, keys)
    src = np.linspace(lo, hi, keys)
    def sample(name):
        return [round(float(np.interp(x, np.arange(len(feat[name])), feat[name])), 4) for x in src]
    return {"type": punch["type"], "side": s, "body": punch["body"],
            "source_peak_t": punch["peak"], "duration": punch["duration"],
            "confidence": punch["confidence"], "t": [round(float(x), 3) for x in ts],
            "extension": sample(f"{s}_ext"), "height": sample(f"{s}_height"),
            "lateral": sample(f"{s}_lateral"), "forward": sample(f"{s}_forward"),
            "elbow_deg": sample(f"{s}_elbow"), "twist_deg": sample("twist"),
            "bounce": sample("bounce")}


def guard_bounce(frames, fps, feat, seconds=2.0):
    """Quietest 2 s window (low wrist speed) -> hip bounce loop."""
    n = int(seconds * fps)
    spd = feat["left_wrist_speed"] + feat["right_wrist_speed"]
    if len(spd) < n:
        return None
    energy = np.convolve(spd, np.ones(n), mode="valid")
    lo = int(np.argmin(energy)); hi = lo + n - 1
    src = np.linspace(lo, hi, 25)
    def sample(name):
        return [round(float(np.interp(x, np.arange(len(feat[name])), feat[name])), 4) for x in src]
    return {"type": "guard_bounce", "duration": seconds, "source_start_t": round(lo / fps, 3),
            "t": [round(float(x), 3) for x in np.linspace(0, 1, 25)],
            "bounce": sample("bounce"), "twist_deg": sample("twist"),
            "left_height": sample("left_height"), "right_height": sample("right_height")}


def overlay(video, frames, punches, out_path, fps):
    import cv2
    cap = cv2.VideoCapture(video)
    w, h = int(cap.get(3)), int(cap.get(4))
    scale = 960 / w
    wr = cv2.VideoWriter(out_path, cv2.VideoWriter_fourcc(*"mp4v"), fps, (960, int(h * scale)))
    bones = [("left_shoulder", "right_shoulder"), ("left_shoulder", "left_elbow"),
             ("left_elbow", "left_wrist"), ("right_shoulder", "right_elbow"),
             ("right_elbow", "right_wrist"), ("left_shoulder", "left_hip"),
             ("right_shoulder", "right_hip"), ("left_hip", "right_hip")]
    by_frame = {f["frame"]: f for f in frames}
    idx = 0
    while True:
        ok, frame = cap.read()
        if not ok:
            break
        frame = cv2.resize(frame, (960, int(h * scale)))
        f = by_frame.get(idx)
        if f and f["joints"]:
            for a, b in bones:
                pa, pb = f["joints"][a], f["joints"][b]
                cv2.line(frame, (int(pa["x"] * 960), int(pa["y"] * frame.shape[0])),
                         (int(pb["x"] * 960), int(pb["y"] * frame.shape[0])), (0, 255, 180), 3)
            for j in ("left_wrist", "right_wrist"):
                p = f["joints"][j]
                cv2.circle(frame, (int(p["x"] * 960), int(p["y"] * frame.shape[0])), 10, (0, 80, 255), -1)
        t = idx / fps
        for p in punches:
            if p["start"] <= t <= p["end"]:
                cv2.putText(frame, f"{p['type'].upper()} {p['side']}", (24, 48),
                            cv2.FONT_HERSHEY_SIMPLEX, 1.2, (0, 255, 255), 3)
        wr.write(frame); idx += 1
    cap.release(); wr.release()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("video")
    ap.add_argument("--out")
    ap.add_argument("--model", default=os.path.join(os.path.dirname(__file__), "pose_landmarker_full.task"))
    ap.add_argument("--overlay", action="store_true")
    ap.add_argument("--stride", type=int, default=1)
    a = ap.parse_args()
    if not os.path.exists(a.model):
        raise SystemExit(f"model missing: {a.model} (see header for download URL)")
    stem = os.path.splitext(os.path.basename(a.video))[0]
    out = a.out or os.path.join(os.path.dirname(os.path.abspath(a.video)), stem + "_mocap")
    os.makedirs(out, exist_ok=True)
    frames, fps, total = extract(a.video, a.model, a.stride)
    detected = sum(1 for f in frames if f["joints"])
    feat = features(frames, fps)
    punches = segment(frames, fps, feat)
    best = {}
    for p in punches:
        key = p["type"] + ("_body" if p["body"] else "")
        if key not in best or p["confidence"] > best[key]["confidence"]:
            best[key] = p
    curves = {k: curve_for(p, fps, feat) for k, p in best.items()}
    gb = guard_bounce(frames, fps, feat)
    if gb:
        curves["guard_bounce"] = gb
    counts = {}
    for p in punches:
        counts[p["type"]] = counts.get(p["type"], 0) + 1
    report = {"video": os.path.basename(a.video), "fps": fps, "frames_sampled": len(frames),
              "frames_detected": detected, "detection_rate": round(detected / max(1, len(frames)), 4),
              "punches": len(punches), "punch_counts": counts,
              "curves_exported": sorted(curves),
              "warnings": []}
    if report["detection_rate"] < 0.8:
        report["warnings"].append("detection <80%: occlusion/lighting; curves from best segments only")
    for name, data in (("landmarks.json", {"fps": fps, "frames": frames}),
                       ("punches.json", [{k: v for k, v in p.items() if not k.startswith("_")} for p in punches]),
                       ("curves.json", curves), ("report.json", report)):
        with open(os.path.join(out, name), "w") as fh:
            json.dump(data, fh, indent=1)
    if a.overlay:
        overlay(a.video, frames, punches, os.path.join(out, "overlay.mp4"), fps / a.stride * a.stride)
    print(json.dumps(report, indent=1))
    print("out:", out)


if __name__ == "__main__":
    main()
