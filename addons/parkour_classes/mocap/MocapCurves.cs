using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Loads keyframe curves exported by tools/mocap/mocap_boxing.py (curves.json) and
// turns them into PoseClips poses, FULL BODY: both arms (guard hand moves),
// hips translation/roll/yaw, spine lean, head bob/weave/turn, and legs
// (knee bend, thigh, foot target, heel-lift pivot) from image-space landmark
// channels. Every channel is re-centred on the curve's guard key and clamped,
// then blended toward a base boxer stance by its tracking visibility, so
// occluded limbs hold stance instead of teleporting.
public class MocapCurve
{
    public string Type = "", Side = "left";
    public float Duration = 0.4f, Confidence, SourcePeak;
    // Phase bounds in normalized time: anticipation/build-up runs
    // 0..WindupT, strike WindupT..PeakT (contact), recovery PeakT..1.
    public float WindupT, PeakT = 0.5f;
    public float[] T = [], Extension = [], Height = [], Lateral = [], Forward = [],
        ElbowDeg = [], TwistDeg = [], Bounce = [], HipShift = [], HipLoad = [],
        HipForward = [], HipTwistDeg = [], WristSpeed = [];
    // Full-body channels (both sides), keyed by pipeline channel name.
    public System.Collections.Generic.Dictionary<string, float[]> Body = new();
    public float[] Ch(string name) => Body.TryGetValue(name, out var v) ? v : [];
    public float Range(string name)
    {
        var v = Ch(name); if (v.Length == 0) return 0f;
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (float x in v) { lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x); }
        return hi - lo;
    }

    public float PeakWristSpeed()
    {
        float m = 0f;
        foreach (float v in WristSpeed) m = Mathf.Max(m, v);
        return m;
    }

    public float Sample(float[] channel, float t)
    {
        if (channel.Length == 0 || T.Length == 0) return 0f;
        if (t <= T[0]) return channel[0];
        for (int i = 1; i < T.Length; i++)
            if (t <= T[i])
            {
                float f = (t - T[i - 1]) / Mathf.Max(0.0001f, T[i] - T[i - 1]);
                return Mathf.Lerp(channel[i - 1], channel[Mathf.Min(i, channel.Length - 1)], f);
            }
        return channel[^1];
    }

    public float PeakExtension()
    {
        float m = 0f;
        foreach (float v in Extension) m = Mathf.Max(m, v);
        return m;
    }
}

public static class MocapCurves
{
    public static Dictionary<string, MocapCurve> Load(string path)
    {
        var result = new Dictionary<string, MocapCurve>();
        if (!FileAccess.FileExists(path)) return result;
        var parsed = Json.ParseString(FileAccess.GetFileAsString(path));
        if (parsed.VariantType != Variant.Type.Dictionary) return result;
        foreach (var (key, value) in parsed.AsGodotDictionary())
        {
            if (value.VariantType != Variant.Type.Dictionary) continue;
            var d = value.AsGodotDictionary();
            float[] Channel(string name)
            {
                if (!d.TryGetValue(name, out var v) || v.VariantType != Variant.Type.Array) return [];
                var arr = v.AsGodotArray();
                var outArr = new float[arr.Count];
                for (int i = 0; i < arr.Count; i++) outArr[i] = (float)arr[i].AsDouble();
                return outArr;
            }
            float Num(string name, float fallback = 0f) =>
                d.TryGetValue(name, out var v) ? (float)v.AsDouble() : fallback;
            result[key.AsString()] = new MocapCurve
            {
                Type = d.TryGetValue("type", out var ty) ? ty.AsString() : key.AsString(),
                Side = d.TryGetValue("side", out var sd) ? sd.AsString() : "left",
                Duration = Mathf.Max(0.12f, Num("duration", 0.4f)),
                Confidence = Num("confidence"),
                SourcePeak = Num("source_peak_t"),
                WindupT = Num("windup_t"), PeakT = Num("peak_t", 0.5f),
                T = Channel("t"), Extension = Channel("extension"), Height = Channel("height"),
                Lateral = Channel("lateral"), Forward = Channel("forward"),
                ElbowDeg = Channel("elbow_deg"), TwistDeg = Channel("twist_deg"), Bounce = Channel("bounce"),
                HipShift = Channel("hip_shift"), HipLoad = Channel("hip_load"),
                HipForward = Channel("hip_forward"), HipTwistDeg = Channel("hip_twist_deg"),
                WristSpeed = Channel("wrist_speed"),
            };
            foreach (string side in new[] { "left", "right" })
                foreach (string c in new[] { "ext", "height", "lateral", "elbow", "knee_deg",
                        "thigh_deg", "ankle_x", "ankle_y", "heel_lift", "foot_yaw", "leg_vis" })
                    result[key.AsString()].Body[$"{side}_{c}"] = Channel($"{side}_{c}");
            foreach (string c in new[] { "stance_width", "stance_len", "spine_lean",
                    "shoulder_roll", "hip_roll", "head_x", "head_y", "head_turn", "shrug", "head_vis" })
                result[key.AsString()].Body[c] = Channel(c);
        }
        return result;
    }

    // One PoseClips pose per exported key, full body. Punching arm follows the
    // curve; guard arm, legs, hips, spine and head follow their captured
    // channels, re-centred on the guard key, clamped, visibility-blended.
    public static ParkourMovement.PoseClips.Pose[] ToPoses(MocapCurve c)
    {
        int keys = Mathf.Max(2, c.T.Length);
        var poses = new ParkourMovement.PoseClips.Pose[keys];
        float twist0 = c.Sample(c.TwistDeg, 0f), hipTwist0 = c.Sample(c.HipTwistDeg, 0f);
        float hipShift0 = c.Sample(c.HipShift, 0f), hipFwd0 = c.Sample(c.HipForward, 0f);
        float hipLoad0 = c.Sample(c.HipLoad, 0f);
        float D(string name, float t) => c.Sample(c.Ch(name), t) - c.Sample(c.Ch(name), 0f);
        float extMin = float.MaxValue, extMax = 0f;
        foreach (float v in c.Extension) { extMin = Mathf.Min(extMin, v); extMax = Mathf.Max(extMax, v); }

        // Captured leg -> PoseClips Leg around a base stance. Knee/thigh deltas
        // carry load + step; ankle_x delta spreads stance; heel-lift delta is
        // the rear-foot pivot (toe point). Low visibility -> base stance, but
        // hip load still bends the knee so the leg never freezes solid.
        ParkourMovement.PoseClips.Leg LegFor(string side, float t, float load, float baseFlex, float baseOut, float baseKnee, float baseToe)
        {
            float vis = Mathf.Clamp(c.Sample(c.Ch(side + "_leg_vis"), t) * 1.6f, 0.15f, 1f);
            float knee = Mathf.Clamp(D(side + "_knee_deg", t) * 1.1f, -22f, 38f) * vis;
            float thigh = Mathf.Clamp(D(side + "_thigh_deg", t), -26f, 26f) * vis;
            float spread = Mathf.Clamp(D(side + "_ankle_x", t) * 26f, -14f, 14f) * vis;
            float step = Mathf.Clamp(D(side + "_ankle_y", t) * 16f, -12f, 12f) * vis;
            float pivot = Mathf.Clamp(D(side + "_heel_lift", t) * 130f, -8f, 42f) * vis;
            float crouch = Mathf.Clamp(load, 0f, 0.3f) * 46f;
            return new ParkourMovement.PoseClips.Leg(
                baseFlex + thigh + step * 0.5f + crouch * 0.5f,
                baseOut + spread,
                Mathf.Max(4f, baseKnee + knee + crouch),
                baseToe + pivot);
        }

        // Guard arm from its captured channels: hand rides up/down/in with the
        // bounce and tucks tighter as the punch extends. Extension influence
        // is capped so a tracking swap can't throw the guard hand out.
        ParkourMovement.PoseClips.Arm GuardFor(string side, float t, float ext)
        {
            float sign = side == "left" ? -1f : 1f;
            float gExt = Mathf.Clamp(D(side + "_ext", t), -0.35f, 0.35f);
            float gH = Mathf.Clamp(D(side + "_height", t), -0.5f, 0.5f);
            float gLat = Mathf.Clamp(D(side + "_lateral", t), -0.5f, 0.5f);
            float elbow = c.Sample(c.Ch(side + "_elbow"), t);
            float bend = elbow > 0f ? Mathf.Clamp((180f - elbow) / 120f, 0f, 1f) : 0.6f;
            var upper = new Vector3(sign * (0.25f - ext * 0.05f), -0.75f + gH * 0.35f + ext * 0.08f,
                0.5f + gExt * 0.4f);
            var fore = new Vector3(-sign * 0.25f + gLat * 0.45f, 0.45f + gH * 0.55f + bend * 0.15f,
                0.85f + gExt * 0.5f - ext * 0.1f);
            return new ParkourMovement.PoseClips.Arm(upper, fore);
        }

        for (int i = 0; i < keys; i++)
        {
            float t = keys == 1 ? 0f : (float)i / (keys - 1);
            float ext = Mathf.Clamp((c.Sample(c.Extension, t) - extMin) / Mathf.Max(0.05f, extMax - extMin), 0f, 1f);
            float height = Mathf.Clamp(c.Sample(c.Height, t), -1f, 0.6f);
            float lateral = Mathf.Clamp(c.Sample(c.Lateral, t), -1.2f, 1.2f);
            float elbow = c.Sample(c.ElbowDeg, t);
            float bend = Mathf.Clamp((180f - elbow) / 120f, 0f, 1f);
            bool left = c.Side == "left";
            float sideSign = left ? -1f : 1f;
            float arc = c.Type == "hook" ? Mathf.Sin(t * Mathf.Pi) * -sideSign * 0.85f : lateral * 0.25f;
            var upper = new Vector3(sideSign * Mathf.Lerp(0.3f, 0.08f, ext), Mathf.Lerp(-0.8f, height * 0.6f, ext), Mathf.Lerp(0.4f, 1.25f, ext));
            var fore = new Vector3(arc, Mathf.Lerp(0.45f, height * 0.7f, ext), Mathf.Lerp(0.85f, 1.5f, ext))
                .Lerp(new Vector3(sideSign * -0.2f, 0.5f, 0.8f), bend * 0.35f * (1f - ext));
            var punchArm = new ParkourMovement.PoseClips.Arm(upper, fore);
            var guardArm = GuardFor(left ? "right" : "left", t, ext);

            float load = Mathf.Clamp(c.Sample(c.HipLoad, t) - hipLoad0, -0.3f, 0.3f);
            float shift = Mathf.Clamp(c.Sample(c.HipShift, t) - hipShift0, -0.6f, 0.6f);
            float drive = Mathf.Clamp(c.Sample(c.HipForward, t) - hipFwd0, -0.6f, 0.6f);
            float bounce = Mathf.Clamp(c.Sample(c.Bounce, t), -0.25f, 0.25f);
            // Chest twist relative to hips (shoulder line minus hip line);
            // hips themselves yaw/roll with the captured pelvis.
            float hipYaw = Mathf.Clamp((c.Sample(c.HipTwistDeg, t) - hipTwist0) * 0.55f, -26f, 26f);
            float twist = Mathf.Clamp(((c.Sample(c.TwistDeg, t) - twist0)
                - (c.Sample(c.HipTwistDeg, t) - hipTwist0)) * 0.8f, -38f, 38f);
            float hipRoll = Mathf.Clamp(D("hip_roll", t), -14f, 14f);
            float lean = Mathf.Clamp(D("spine_lean", t), -16f, 16f);
            float shoulderRoll = Mathf.Clamp(D("shoulder_roll", t), -16f, 16f);
            // Head: weave (x), bob/chin tuck (y), turn toward the bag.
            float headVis = Mathf.Clamp(c.Sample(c.Ch("head_vis"), t) * 1.4f, 0.2f, 1f);
            float headX = Mathf.Clamp(D("head_x", t) * 55f, -18f, 18f) * headVis;
            float headY = Mathf.Clamp(D("head_y", t) * 55f, -16f, 20f) * headVis;
            float headTurn = Mathf.Clamp(D("head_turn", t) * 70f, -24f, 24f) * headVis;
            float shrug = Mathf.Clamp(D("shrug", t) * -30f, -8f, 10f);

            poses[i] = new ParkourMovement.PoseClips.Pose(t,
                LegFor("left", t, load, 18, 8, 28, 5),
                LegFor("right", t, load, -6, 10, 24, 15),
                left ? punchArm : guardArm, left ? guardArm : punchArm)
            {
                Twist = twist,
                Bend = 7f + ext * 6f + load * 10f + lean * 0.7f,
                Side = shoulderRoll * 0.55f + headX * 0.25f,
                Nod = 6f + headY + shrug * 0.4f,
                Turn = headTurn - twist * 0.35f,
                Yaw = hipYaw,
                Roll = hipRoll,
                Pitch = lean * 0.35f + drive * 8f,
                Hips = new Vector3(shift * 0.2f + headX * 0.004f,
                    -0.04f + bounce * 0.4f - load * 0.24f,
                    drive * 0.2f + ext * 0.05f),
            };
        }
        return poses;
    }
}
