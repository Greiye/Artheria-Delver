using System;
using Godot;

namespace SteamPower;

// Smoke, steam and sound of any engine, all made in code: no files. Put it under the vehicle and say where the openings are. Size 1 is a
// wagon; smaller is thinner smoke and higher notes.
public partial class SteamEffects : Node3D
{
    public SteamEngine Engine { get; init; }
    public float Size { get; init; } = 1f;
    public Vector3 Chimney { get; init; }               // the openings, in the space of the vehicle
    public Vector3 Safety { get; init; }
    public Vector3 Whistle { get; init; }
    public Vector3 Seams { get; init; }                 // where a leaking boiler shows it
    public Func<Vector3> Going { get; init; } = () => Vector3.Zero;     // m/s, global
    [Export] public float Volume { get; set; } = 0f;    // dB on everything

    private const int Rate = 22050, Pad = 8;
    private static AudioStreamWav _chuff, _hiss, _blow;

    private CpuParticles3D _smoke, _puffs, _valve, _plume, _weeps;
    private AudioStreamPlayer3D _beats, _fire, _leak, _pipe;
    private float _puffing, _sound;

    public override void _Ready()
    {
        _smoke = Cloud(Chimney, 46, 2.6f, new(0.27f, 0.26f, 0.25f, 0.5f), 0.22f, 1.1f, 1.6f);
        _puffs = Cloud(Chimney, 44, 1.5f, new(0.93f, 0.93f, 0.92f, 0.6f), 0.18f, 1.2f, 4.5f);
        _valve = Cloud(Safety, 24, 0.9f, new(0.96f, 0.96f, 0.96f, 0.55f), 0.08f, 0.9f, 7f);
        _plume = Cloud(Whistle, 14, 0.5f, new(0.96f, 0.96f, 0.96f, 0.6f), 0.05f, 0.5f, 5f);
        _weeps = Cloud(Seams, 26, 0.8f, new(0.96f, 0.96f, 0.96f, 0.5f), 0.07f, 0.7f, 3f);
        _beats = Voice(_chuff ??= Loopless(Chuff()), Chimney, 8f, 80f);
        _beats.MaxPolyphony = 5;
        _leak = Voice(_hiss ??= Looped(Hiss()), Safety, 6f, 60f);
        _fire = Voice(_hiss, Vector3.Zero, 2f, 18f);
        _pipe = Voice(_blow ??= Looped(Blow()), Whistle, 14f, 170f);
        Engine.Chuffed += Chuffs;
    }

    public override void _ExitTree() => Engine.Chuffed -= Chuffs;

    private void Chuffs(float effort)
    {
        _puffing = 0.16f;
        _beats.VolumeDb = Volume + Mathf.Lerp(-22f, 0f, Mathf.Sqrt(effort));
        _beats.PitchScale = (0.9f + GD.Randf() * 0.12f + effort * 0.12f) / Mathf.Sqrt(Size);
        _beats.Play();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        var boiler = Engine.Boiler;
        _puffing -= dt;
        Set(_smoke, boiler.Lit);
        Set(_puffs, _puffing > 0f);
        Set(_valve, boiler.Blowing);
        Set(_plume, Engine.Sounding);
        bool leaks = boiler.Tightness < 0.85f && boiler.HasSteam;
        Set(_weeps, leaks);
        _smoke.SpeedScale = 0.7f + boiler.Glow * 0.5f;
        // What leaves a moving chimney goes along with it for a moment only
        Vector3 local = GlobalBasis.Inverse() * Going() * 0.35f;
        foreach (var cloud in new[] { _smoke, _puffs, _valve, _plume, _weeps }) cloud.Direction = (Vector3.Up * cloud.InitialVelocityMax + local).Normalized();
        Hold(_leak, boiler.Blowing ? -3f : leaks ? Mathf.Lerp(-8f, -22f, boiler.Tightness) : -80f, 1f);
        Hold(_fire, boiler.Lit ? -26f + boiler.Glow * 5f : -80f, 0.35f);
        _sound = Mathf.MoveToward(_sound, Engine.Sounding ? 1f : 0f, dt * 9f);
        Hold(_pipe, _sound > 0f ? Mathf.LinearToDb(_sound) : -80f, (0.94f + 0.06f * _sound) / Mathf.Sqrt(Size));
    }

    private static void Set(CpuParticles3D cloud, bool on) { if (cloud.Emitting != on) cloud.Emitting = on; }

    private void Hold(AudioStreamPlayer3D voice, float db, float pitch)
    {
        bool on = db > -70f;
        if (voice.Playing != on) { if (on) voice.Play(); else voice.Stop(); }
        if (on) (voice.VolumeDb, voice.PitchScale) = (Volume + db, pitch);
    }

    private AudioStreamPlayer3D Voice(AudioStream stream, Vector3 at, float unit, float far)
    {
        var voice = new AudioStreamPlayer3D { Stream = stream, Position = at, UnitSize = unit * Size, MaxDistance = far };
        AddChild(voice);
        return voice;
    }

    private CpuParticles3D Cloud(Vector3 at, int amount, float life, Color color, float from, float to, float speed)
    {
        from *= Mathf.Sqrt(Size); to *= Mathf.Sqrt(Size);
        var grows = new Curve();
        grows.AddPoint(new(0f, from / to)); grows.AddPoint(new(1f, 1f));
        var fades = new Gradient { Offsets = [0f, 0.15f, 1f], Colors = [color with { A = color.A * 0.6f }, color, color with { A = 0f }] };
        var cloud = new CpuParticles3D
        {
            Position = at, Amount = amount, Lifetime = life, Emitting = false, LocalCoords = false, Randomness = 0.3f,
            Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 4, Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex, Roughness = 1f } },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Direction = Vector3.Up, Spread = 9f, InitialVelocityMin = speed * 0.7f, InitialVelocityMax = speed, Gravity = Vector3.Up * 0.5f, DampingMin = speed * 0.5f, DampingMax = speed * 0.7f,
            ScaleAmountMin = to * 0.7f, ScaleAmountMax = to, ScaleAmountCurve = grows, ColorRamp = fades,
        };
        AddChild(cloud);
        return cloud;
    }

    // ---------- the sounds ----------
    private static float[] Noise(int length, int seed, float low, float high)
    {
        // White noise through one pole down from `high` and one up from `low`, Hz
        var random = new Random(seed);
        var made = new float[length];
        float down = 1f - MathF.Exp(-MathF.Tau * high / Rate), up = 1f - MathF.Exp(-MathF.Tau * low / Rate), a = 0f, b = 0f;
        for (int i = -2000; i < length; i++)
        {
            a += ((float)random.NextDouble() * 2f - 1f - a) * down;
            b += (a - b) * up;
            if (i >= 0) made[i] = a - b;
        }
        return made;
    }

    // Steam let go up a pipe: a hard front, a hollow body, a tail
    private static float[] Chuff()
    {
        var wide = Noise(Rate * 26 / 100, 3, 140f, 1300f);
        for (int i = 0; i < wide.Length; i++)
        {
            float t = i / (float)Rate;
            wide[i] = wide[i] * MathF.Min(t / 0.006f, 1f) * (MathF.Exp(-t * 17f) + 0.12f * MathF.Exp(-t * 6f)) + 0.12f * MathF.Sin(MathF.Tau * 88f * t) * MathF.Exp(-t * 24f);
            wide[i] *= MathF.Min((wide.Length - i) / 300f, 1f);
        }
        return wide;
    }

    private static float[] Hiss() => Seamless(Noise(Rate * 3 / 2, 5, 1800f, 7000f));

    // Three bells a chord apart, with breath in them. Each goes round a whole number of times, so the loop has no seam
    private static float[] Blow()
    {
        var breath = Seamless(Noise(Rate + 2000, 9, 500f, 3000f), 2000);
        for (int i = 0; i < breath.Length; i++)
        {
            float t = i / (float)Rate, sum = breath[i] * 0.5f, shake = 1f + 0.05f * MathF.Sin(MathF.Tau * 6f * t);
            foreach (float hz in new[] { 392f, 494f, 587f }) sum += shake * (MathF.Sin(MathF.Tau * hz * t) + 0.3f * MathF.Sin(MathF.Tau * 2f * hz * t) + 0.12f * MathF.Sin(MathF.Tau * 3f * hz * t));
            breath[i] = sum;
        }
        return breath;
    }

    // The end faded into the beginning
    private static float[] Seamless(float[] from, int over = 3000)
    {
        var made = from[..^over];
        for (int i = 0; i < over; i++) { float k = i / (float)over; made[i] = made[i] * MathF.Sqrt(k) + from[made.Length + i] * MathF.Sqrt(1f - k); }
        return made;
    }

    private static AudioStreamWav Loopless(float[] made) => new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = Bytes(made, 0) };

    // With a few samples past both ends, which the mixer reads when it goes round: without them it clicks
    private static AudioStreamWav Looped(float[] made) => new() { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = Bytes(made, Pad), LoopMode = AudioStreamWav.LoopModeEnum.Forward, LoopBegin = Pad, LoopEnd = Pad + made.Length };

    private static byte[] Bytes(float[] made, int pad)
    {
        float most = 0f;
        foreach (float v in made) most = MathF.Max(most, MathF.Abs(v));
        var bytes = new byte[(made.Length + 2 * pad) * 2];
        for (int i = 0; i < made.Length + 2 * pad; i++)
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (short)(made[((i - pad) % made.Length + made.Length) % made.Length] / most * 29000f));
        return bytes;
    }
}
