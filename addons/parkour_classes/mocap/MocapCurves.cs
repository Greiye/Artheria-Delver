using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Loads keyframe curves exported by tools/mocap/mocap_boxing.py (curves.json) and
// turns them into PoseClips poses: arm directions from wrist extension/height/
// lateral/forward + elbow angle, chest twist and hip bounce from the capture.
// Legs are a fixed boxer stance: single-camera bag footage hides them, so the
// pipeline honestly does not export leg curves.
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
        }
        return result;
    }

    // One PoseClips pose per exported key. Punching arm follows the curve; the
    // other hand stays in guard. Twist is re-centred on the curve's first key so
    // camera yaw does not rotate the character.
    public static ParkourMovement.PoseClips.Pose[] ToPoses(MocapCurve c)
    {
        int keys = Mathf.Max(2, c.T.Length);
        var poses = new ParkourMovement.PoseClips.Pose[keys];
        float twist0 = c.Sample(c.TwistDeg, 0f);
        float hipShift0 = c.Sample(c.HipShift, 0f), hipFwd0 = c.Sample(c.HipForward, 0f);
        float hipLoad0 = c.Sample(c.HipLoad, 0f);
        var guard = new ParkourMovement.PoseClips.Arm(new Vector3(0.25f, -0.75f, 0.5f), new Vector3(-0.25f, 0.45f, 0.85f));
        for (int i = 0; i < keys; i++)
        {
            float t = keys == 1 ? 0f : (float)i / (keys - 1);
            // Extension normalized within the curve: world-depth (forward) is the
            // noisiest channel from one camera, extension is the reliable drive.
            float extMin = float.MaxValue, extMax = 0f;
            foreach (float v in c.Extension) { extMin = Mathf.Min(extMin, v); extMax = Mathf.Max(extMax, v); }
            float ext = Mathf.Clamp((c.Sample(c.Extension, t) - extMin) / Mathf.Max(0.05f, extMax - extMin), 0f, 1f);
            float height = Mathf.Clamp(c.Sample(c.Height, t), -1f, 0.6f);
            float lateral = Mathf.Clamp(c.Sample(c.Lateral, t), -1.2f, 1.2f);
            float elbow = c.Sample(c.ElbowDeg, t);           // 180 = straight
            float bend = Mathf.Clamp((180f - elbow) / 120f, 0f, 1f);
            bool left = c.Side == "left";
            float sideSign = left ? -1f : 1f;
            float arc = c.Type == "hook" ? Mathf.Sin(t * Mathf.Pi) * -sideSign * 0.85f : lateral * 0.25f;
            var upper = new Vector3(sideSign * Mathf.Lerp(0.3f, 0.08f, ext), Mathf.Lerp(-0.8f, height * 0.6f, ext), Mathf.Lerp(0.4f, 1.25f, ext));
            var fore = new Vector3(arc, Mathf.Lerp(0.45f, height * 0.7f, ext), Mathf.Lerp(0.85f, 1.5f, ext))
                .Lerp(new Vector3(sideSign * -0.2f, 0.5f, 0.8f), bend * 0.35f * (1f - ext));
            var punchArm = new ParkourMovement.PoseClips.Arm(upper, fore);
            float twist = Mathf.Clamp((c.Sample(c.TwistDeg, t) - twist0) * 0.7f, -38f, 38f);
            float bounce = Mathf.Clamp(c.Sample(c.Bounce, t), -0.25f, 0.25f);
            // Build-up in the body: hips shift/load from the capture (weight
            // onto the back foot, sink, then drive forward through contact).
            float load = Mathf.Clamp(c.Sample(c.HipLoad, t) - hipLoad0, -0.3f, 0.3f);
            float shift = Mathf.Clamp(c.Sample(c.HipShift, t) - hipShift0, -0.6f, 0.6f);
            float drive = Mathf.Clamp(c.Sample(c.HipForward, t) - hipFwd0, -0.6f, 0.6f);
            float crouch = Mathf.Clamp(load, 0f, 0.3f) * 40f;
            var legL = new ParkourMovement.PoseClips.Leg(18 + crouch, 8, 28 + crouch, 5);
            var legR = new ParkourMovement.PoseClips.Leg(-6 + crouch * 0.6f, 10, 24 + crouch, 15);
            poses[i] = new ParkourMovement.PoseClips.Pose(t, legL, legR,
                left ? punchArm : guard, left ? guard : punchArm)
            {
                Twist = twist, Bend = 7f + ext * 6f + load * 10f,
                Hips = new Vector3(shift * 0.18f, -0.04f + bounce * 0.35f - load * 0.22f, drive * 0.18f),
            };
        }
        return poses;
    }
}
