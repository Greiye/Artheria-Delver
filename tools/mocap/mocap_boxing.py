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
Full-body curves: arms (both, so the guard hand moves), hips, spine/head,
and legs. Leg/head channels come from IMAGE coords (world landmarks distort
legs: median knee bend ~70 deg vs ~20 deg image-space) with low-visibility
samples masked out and interpolated, so occluded feet hold instead of
teleporting. Visibility channels ride along so the game can blend toward a
base stance when tracking is weak.
"""
import argparse, json, math, os, sys
import numpy as np

# All 33 MediaPipe Pose landmarks, in index order.
LANDMARK_NAMES = [
    "nose", "left_eye_inner", "left_eye", "left_eye_outer", "right_eye_inner",
    "right_eye", "right_eye_outer", "left_ear", "right_ear", "mouth_left",
    "mouth_right", "left_shoulder", "right_shoulder", "left_elbow", "right_elbow",
    "left_wrist", "right_wrist", "left_pinky", "right_pinky", "left_index",
    "right_index", "left_thumb", "right_thumb", "left_hip", "right_hip",
    "left_knee", "right_knee", "left_ankle", "right_ankle", "left_heel",
    "right_heel", "left_foot_index", "right_foot_index",
]
JOINTS = {name: i for i, name in enumerate(LANDMARK_NAMES)}
SIDES = ("left", "right")

# Full-body skeleton connections (MediaPipe POSE_CONNECTIONS).
CONNECTIONS = [
    (0, 1), (1, 2), (2, 3), (3, 7), (0, 4), (4, 5), (5, 6), (6, 8), (9, 10),
    (11, 12), (11, 13), (13, 15), (15, 17), (15, 19), (15, 21), (17, 19),
    (12, 14), (14, 16), (16, 18), (16, 20), (16, 22), (18, 20),
    (11, 23), (12, 24), (23, 24), (23, 25), (24, 26), (25, 27), (26, 28),
    (27, 29), (28, 30), (29, 31), (30, 32), (27, 31), (28, 32),
]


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


def median_filter(a, win=5):
    """Kill single-frame tracking spikes (landmark swaps, torso collapse)."""
    if len(a) < win:
        return a
    pad = np.pad(a, win // 2, mode="edge")
    return np.array([np.median(pad[i:i + win]) for i in range(len(a))])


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
        # Median+clip: landmark teleports otherwise read as 20+ torso/s.
        feat[f"{s}_wrist_speed"] = np.clip(
            median_filter(np.linalg.norm(np.gradient(wr, axis=0), axis=1) * fps / torso), 0, 8)
    sh_line = P["left_shoulder"] - P["right_shoulder"]
    # Unwrap so +-180 flips from tracking swaps don't become spin spikes.
    feat["twist"] = median_filter(np.degrees(np.unwrap(np.arctan2(sh_line[:, 2], sh_line[:, 0]))))
    hip_line = P["left_hip"] - P["right_hip"]
    feat["hip_twist"] = median_filter(np.degrees(np.unwrap(np.arctan2(hip_line[:, 2], hip_line[:, 0]))))
    # World landmarks are hip-centred, so hip height/shift must come from
    # IMAGE coords (normalized, y down), scaled by image torso length.
    I = {j: np.stack([fill_smooth(series(frames, j, k)) for k in ("x", "y")], 1) for j in JOINTS}
    itorso = fill_smooth(np.maximum(np.linalg.norm((I["left_shoulder"] + I["right_shoulder"]) / 2
                                       - (I["left_hip"] + I["right_hip"]) / 2, axis=1), 0.08), 15)
    hip_mid_i = (I["left_hip"] + I["right_hip"]) / 2
    ankle_mid_i = (I["left_ankle"] + I["right_ankle"]) / 2
    feat["hip_y"] = median_filter(hip_mid_i[:, 1])
    feat["bounce"] = np.clip(-(feat["hip_y"] - fill_smooth(feat["hip_y"], int(fps) | 1)) / itorso, -0.6, 0.6)
    # Weight shift: hip centre lateral offset from ankle centre, and hip load
    # (crouch depth vs slow baseline). These carry the anticipation build-up:
    # weight loads onto the back foot and hips sink before the strike.
    feat["hip_shift"] = np.clip(median_filter((hip_mid_i[:, 0] - ankle_mid_i[:, 0]) / itorso), -1.2, 1.2)
    feat["hip_load"] = np.clip((feat["hip_y"] - fill_smooth(feat["hip_y"], int(fps * 2) | 1)) / itorso, -0.6, 0.6)
    hip_mid = (P["left_hip"] + P["right_hip"]) / 2
    ankle_mid = (P["left_ankle"] + P["right_ankle"]) / 2
    feat["hip_forward"] = -(hip_mid[:, 2] - ankle_mid[:, 2]) / torso
    # ---- Full body (image space, visibility-masked) ----
    def masked(joint):
        """Image coords with low-visibility samples dropped -> interpolated."""
        xy = np.stack([series(frames, joint, "x"), series(frames, joint, "y")], 1)
        xy[series(frames, joint, "vis") < 0.3] = np.nan
        return np.stack([fill_smooth(xy[:, 0]), fill_smooth(xy[:, 1])], 1)
    M = {j: masked(j) for j in JOINTS}
    def angle_at(a, b, c):
        v1, v2 = a - b, c - b
        cosang = np.einsum("ij,ij->i", v1, v2) / (np.linalg.norm(v1, axis=1) * np.linalg.norm(v2, axis=1) + 1e-9)
        return np.degrees(np.arccos(np.clip(cosang, -1, 1)))
    for s in SIDES:
        # Knee bend (0 = straight), thigh angle from vertical in image plane.
        feat[f"{s}_knee_deg"] = np.clip(fill_smooth(median_filter(180 - angle_at(M[f"{s}_hip"], M[f"{s}_knee"], M[f"{s}_ankle"])), 5), 0, 90)
        thigh = M[f"{s}_knee"] - M[f"{s}_hip"]
        feat[f"{s}_thigh_deg"] = np.clip(median_filter(np.degrees(np.arctan2(thigh[:, 0], thigh[:, 1]))), -70, 70)
        # Foot target relative to its hip, torso units: step in/out + stance.
        ank = (M[f"{s}_ankle"] - M[f"{s}_hip"]) / itorso[:, None]
        feat[f"{s}_ankle_x"] = np.clip(fill_smooth(median_filter(ank[:, 0]), 5), -0.9, 0.9)
        feat[f"{s}_ankle_y"] = np.clip(median_filter(ank[:, 1]), -0.2, 2.2)
        # Heel lift (rear-foot pivot on cross/hook): heel above toe line.
        feat[f"{s}_heel_lift"] = np.clip(fill_smooth(median_filter(
            (M[f"{s}_foot_index"][:, 1] - M[f"{s}_heel"][:, 1]) / itorso), 5), -0.35, 0.5)
        foot = M[f"{s}_foot_index"] - M[f"{s}_heel"]
        feat[f"{s}_foot_yaw"] = np.clip(median_filter(np.degrees(np.arctan2(foot[:, 1], foot[:, 0]))), -90, 90)
        feat[f"{s}_leg_vis"] = np.clip(fill_smooth(
            (series(frames, f"{s}_knee", "vis") + series(frames, f"{s}_ankle", "vis")) / 2, 5), 0, 1)
    feat["stance_width"] = np.clip(median_filter(
        np.abs(M["left_ankle"][:, 0] - M["right_ankle"][:, 0]) / itorso), 0, 2)
    feat["stance_len"] = np.clip(median_filter(
        (M["left_ankle"][:, 1] - M["right_ankle"][:, 1]) / itorso), -1, 1)
    # Spine lean / shoulder & hip roll in image plane (deg from vertical/horizontal).
    sh_mid_i = (M["left_shoulder"] + M["right_shoulder"]) / 2
    spine = sh_mid_i - hip_mid_i
    feat["spine_lean"] = np.clip(fill_smooth(median_filter(np.degrees(np.arctan2(spine[:, 0], -spine[:, 1]))), 5), -35, 35)
    sh_line_i = M["left_shoulder"] - M["right_shoulder"]
    feat["shoulder_roll"] = np.clip(median_filter(np.degrees(np.arctan2(sh_line_i[:, 1], sh_line_i[:, 0]))), -60, 60)
    hip_line_i = M["left_hip"] - M["right_hip"]
    feat["hip_roll"] = np.clip(median_filter(np.degrees(np.arctan2(hip_line_i[:, 1], hip_line_i[:, 0]))), -60, 60)
    # Head: bob/weave (nose vs shoulder centre), chin tuck, turn, shrug.
    nose = M["nose"]
    feat["head_x"] = np.clip(median_filter((nose[:, 0] - sh_mid_i[:, 0]) / itorso), -1, 1)
    feat["head_y"] = np.clip(median_filter((nose[:, 1] - sh_mid_i[:, 1]) / itorso), -1.2, 0.4)
    ear_mid = (M["left_ear"] + M["right_ear"]) / 2
    feat["head_turn"] = np.clip(median_filter((nose[:, 0] - ear_mid[:, 0]) / itorso), -0.6, 0.6)
    feat["shrug"] = np.clip(median_filter(np.abs(ear_mid[:, 1] - sh_mid_i[:, 1]) / itorso), 0, 1.2)
    feat["head_vis"] = np.clip(fill_smooth(series(frames, "nose", "vis"), 5), 0, 1)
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
            # Full guard->peak->guard window for the curve: anticipation
            # (pull-back / hip load) before the strike and follow-through /
            # recovery after it, at real source timing. Ends trim to the
            # nearest wrist-speed minimum (guard stillness) inside the span.
            wlo = max(0, pk - int(0.65 * fps))
            whi = min(len(ext) - 1, pk + int(0.85 * fps))
            guard_lo = wlo + int(np.argmin(spd[wlo:max(wlo + 1, pk - int(0.18 * fps))]))
            guard_hi = pk + int(0.18 * fps) + int(np.argmin(spd[pk + int(0.18 * fps):whi + 1])) \
                if whi > pk + int(0.18 * fps) else whi
            wlo, whi = min(guard_lo, pk - 2), max(guard_hi, pk + 2)
            # Wind-up end = extension minimum (deepest pull-back) before peak.
            wind = wlo + int(np.argmin(ext[wlo:pk + 1]))
            punches.append({
                "type": kind, "side": s, "body": body,
                "start": round(wlo / fps, 3), "peak": round(pk / fps, 3), "end": round(whi / fps, 3),
                "windup_end": round(wind / fps, 3),
                "duration": round((whi - wlo) / fps, 3),
                "confidence": round(min(1.0, mean_vis * (0.6 + 0.4 * min(1.0, ext[pk] / 1.4))), 3),
                "features": {"extension": round(float(ext[pk]), 3), "elbow_deg": round(elbow, 1),
                             "arc": round(float(arc), 3), "rise": round(float(rise), 3),
                             "reach": round(float(reach), 3), "wrist_vis": round(mean_vis, 3),
                             "peak_speed": round(float(spd[lo:hi+1].max()), 2),
                             "windup_pullback": round(float(ext[wlo] - ext[wind]), 3),
                             "hip_load_range": round(float(feat["hip_load"][wlo:pk+1].max()
                                                            - feat["hip_load"][wlo:pk+1].min()), 3)},
                "_lo": wlo, "_pk": pk, "_hi": whi, "_wind": wind})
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


# Channels exported on every curve (punch + guard bounce): both arms (guard
# hand included), legs/feet, stance, spine, head, visibility for blending.
FULL_BODY = (
    [f"{s}_{c}" for s in SIDES for c in
     ("ext", "height", "lateral", "elbow", "knee_deg", "thigh_deg",
      "ankle_x", "ankle_y", "heel_lift", "foot_yaw", "leg_vis")]
    + ["stance_width", "stance_len", "spine_lean", "shoulder_roll",
       "hip_roll", "head_x", "head_y", "head_turn", "shrug", "head_vis"])


def curve_for(punch, fps, feat, keys=25):
    """Full guard->windup->peak->recovery curve at REAL source timing.

    t is normalized 0..1 across the window, but duration is the unmodified
    source window length in seconds: playback at 1/duration reproduces the
    captured tempo, build-up included. windup_t / peak_t mark phase bounds
    in normalized time (anticipation ends at windup_t, contact at peak_t).
    """
    lo, hi, s = punch["_lo"], punch["_hi"], punch["side"]
    ts = np.linspace(0, 1, keys)
    src = np.linspace(lo, hi, keys)
    def sample(name):
        return [round(float(np.interp(x, np.arange(len(feat[name])), feat[name])), 4) for x in src]
    span = max(1, hi - lo)
    return {"type": punch["type"], "side": s, "body": punch["body"],
            "source_peak_t": punch["peak"], "duration": punch["duration"],
            "confidence": punch["confidence"], "t": [round(float(x), 3) for x in ts],
            "windup_t": round((punch["_wind"] - lo) / span, 3),
            "peak_t": round((punch["_pk"] - lo) / span, 3),
            "extension": sample(f"{s}_ext"), "height": sample(f"{s}_height"),
            "lateral": sample(f"{s}_lateral"), "forward": sample(f"{s}_forward"),
            "elbow_deg": sample(f"{s}_elbow"), "twist_deg": sample("twist"),
            "hip_twist_deg": sample("hip_twist"), "bounce": sample("bounce"),
            "hip_shift": sample("hip_shift"), "hip_load": sample("hip_load"),
            "hip_forward": sample("hip_forward"),
            "wrist_speed": sample(f"{s}_wrist_speed"),
            **{name: sample(name) for name in FULL_BODY}}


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
    return {"type": "guard_bounce", "side": "left", "duration": seconds,
            "source_start_t": round(lo / fps, 3), "source_peak_t": round((lo + n // 2) / fps, 3),
            "windup_t": 0.25, "peak_t": 0.5, "confidence": 0.8,
            "t": [round(float(x), 3) for x in np.linspace(0, 1, 25)],
            "extension": sample("left_ext"), "height": sample("left_height"),
            "lateral": sample("left_lateral"), "forward": sample("left_forward"),
            "elbow_deg": sample("left_elbow"), "twist_deg": sample("twist"),
            "hip_twist_deg": sample("hip_twist"), "bounce": sample("bounce"),
            "hip_shift": sample("hip_shift"), "hip_load": sample("hip_load"),
            "hip_forward": sample("hip_forward"), "wrist_speed": sample("left_wrist_speed"),
            **{name: sample(name) for name in FULL_BODY}}


def overlay(video, frames, punches, out_path, fps, width=1280):
    """Draw the FULL 33-landmark skeleton per frame over the real video.

    Left side cyan, right side orange, centre white (BGR below). Segment
    alpha scales with the lower endpoint visibility, so occluded limbs fade
    instead of pretending to be tracked. Punch label shows phase:
    WINDUP (build-up) -> STRIKE -> RECOVER, plus a running timestamp.
    `video` may be the full-res original while inference ran on a proxy:
    landmark coords are normalized, so they map onto either.
    """
    import cv2
    cap = cv2.VideoCapture(video)
    w, h = int(cap.get(3)), int(cap.get(4))
    out_h = int(h * width / w) // 2 * 2
    wr = cv2.VideoWriter(out_path, cv2.VideoWriter_fourcc(*"mp4v"), fps, (width, out_h))
    by_frame = {f["frame"]: f for f in frames}
    idx = 0
    while True:
        ok, frame = cap.read()
        if not ok:
            break
        frame = cv2.resize(frame, (width, out_h))
        f = by_frame.get(idx)
        if f and f["joints"]:
            joints = f["joints"]
            def pt(i):
                p = joints[LANDMARK_NAMES[i]]
                return (int(p["x"] * width), int(p["y"] * out_h)), p["vis"]
            layer = frame.copy()
            for a, b in CONNECTIONS:
                pa, va = pt(a); pb, vb = pt(b)
                vis = min(va, vb)
                if vis < 0.15:
                    continue
                if LANDMARK_NAMES[a].startswith("left") or LANDMARK_NAMES[b].startswith("left"):
                    color = (255, 220, 0)       # cyan, BGR
                elif LANDMARK_NAMES[a].startswith("right") or LANDMARK_NAMES[b].startswith("right"):
                    color = (0, 140, 255)       # orange, BGR
                else:
                    color = (255, 255, 255)
                thick = 4 if max(a, b) >= 11 else 2
                cv2.line(layer, pa, pb, color, thick, cv2.LINE_AA)
            for i, name in enumerate(LANDMARK_NAMES):
                p, vis = pt(i)
                if vis < 0.15:
                    continue
                r = 7 if name.endswith("wrist") else 4 if i >= 11 else 3
                cv2.circle(layer, p, r, (0, 60, 255) if name.endswith("wrist") else (255, 255, 255), -1, cv2.LINE_AA)
            # Head ring around nose/ears so head tracking reads at a glance.
            nose, nvis = pt(0)
            if nvis >= 0.15:
                cv2.circle(layer, nose, 16, (255, 255, 255), 2, cv2.LINE_AA)
            alpha = 0.92
            frame = cv2.addWeighted(layer, alpha, frame, 1 - alpha, 0)
        t = idx / fps
        label = None
        for p in punches:
            if p["start"] <= t <= p["end"]:
                phase = "WINDUP" if t < p.get("windup_end", p["peak"]) else \
                        "STRIKE" if t <= p["peak"] + 0.05 else "RECOVER"
                label = f"{p['type'].upper()} {p['side']}  {phase}"
                break
        cv2.rectangle(frame, (0, 0), (width, 54), (0, 0, 0), -1)
        cv2.putText(frame, f"t={t:6.2f}s", (width - 230, 38),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.95, (255, 255, 255), 2, cv2.LINE_AA)
        if label:
            cv2.putText(frame, label, (20, 38), cv2.FONT_HERSHEY_SIMPLEX,
                        1.05, (0, 255, 255), 3, cv2.LINE_AA)
        wr.write(frame); idx += 1
    cap.release(); wr.release()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("video")
    ap.add_argument("--out")
    ap.add_argument("--model", default=os.path.join(os.path.dirname(__file__), "pose_landmarker_lite.task"))
    ap.add_argument("--overlay", action="store_true")
    ap.add_argument("--overlay-video", help="draw overlay on this (e.g. full-res original) instead of the inference video")
    ap.add_argument("--overlay-only", action="store_true",
                    help="skip inference; redraw overlay.mp4 from existing landmarks.json/punches.json in --out")
    ap.add_argument("--stride", type=int, default=1)
    ap.add_argument("--from-landmarks", action="store_true",
                    help="skip inference; recompute punches/curves/report from landmarks.json in --out")
    a = ap.parse_args()
    if not a.overlay_only and not a.from_landmarks and not os.path.exists(a.model):
        raise SystemExit(f"model missing: {a.model} (see header for download URL)")
    stem = os.path.splitext(os.path.basename(a.video))[0]
    out = a.out or os.path.join(os.path.dirname(os.path.abspath(a.video)), stem + "_mocap")
    os.makedirs(out, exist_ok=True)
    if a.overlay_only:
        with open(os.path.join(out, "landmarks.json")) as fh:
            data = json.load(fh)
        with open(os.path.join(out, "punches.json")) as fh:
            punches = json.load(fh)
        overlay(a.overlay_video or a.video, data["frames"], punches,
                os.path.join(out, "overlay.mp4"), data["fps"])
        print("overlay redrawn:", os.path.join(out, "overlay.mp4"))
        return
    if a.from_landmarks:
        with open(os.path.join(out, "landmarks.json")) as fh:
            data = json.load(fh)
        frames, fps, total = data["frames"], data["fps"], len(data["frames"])
    else:
        frames, fps, total = extract(a.video, a.model, a.stride)
    detected = sum(1 for f in frames if f["joints"])
    feat = features(frames, fps)
    punches = segment(frames, fps, feat)
    def curve_score(p):
        # Prefer clean examples with a real build-up: sane full-window
        # duration and contact well into the window, not at its edge.
        peak_share = (p["peak"] - p["start"]) / max(0.01, p["duration"])
        return (p["confidence"] + (0.15 if 0.8 <= p["duration"] <= 1.6 else 0)
                + min(0.2, peak_share * 0.3) - (0.25 if peak_share > 0.7 else 0))
    best = {}
    for p in punches:
        key = p["type"] + ("_body" if p["body"] else "")
        if key not in best or curve_score(p) > curve_score(best[key]):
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
        overlay(a.overlay_video or a.video, frames, punches,
                os.path.join(out, "overlay.mp4"), fps)
    print(json.dumps(report, indent=1))
    print("out:", out)


if __name__ == "__main__":
    main()
