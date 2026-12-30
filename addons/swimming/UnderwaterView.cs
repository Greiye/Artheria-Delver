using System;
using Godot;

namespace Swimming;

// What the eye and ear get of being under water: the waterline over the lens, fog, bubbles past the camera and dull sound.
// Watches whichever camera is in use, so that cutscenes are wet too.
public partial class UnderwaterView : CanvasLayer
{
    public Func<float> Air { get; init; } = () => 1f;               // breath left, 0 to 1
    public string[] Dulled { get; init; } = [];                     // the sound buses that go dull
    public Color Fog { get; init; } = new(0.035f, 0.17f, 0.2f);
    public float Murk { get; init; } = 0.045f;                      // per metre: how soon things fade
    public bool IsUnder { get; private set; }

    private const float Lens = 0.22f, DullHz = 650f;                // how far before the eye the waterline is seen, m
    private readonly ShaderMaterial _look = new() { Shader = GD.Load<Shader>("res://addons/swimming/underwater.gdshader") };
    private ColorRect _pane;
    private AudioStreamPlayer _murmur;
    private Camera3D _camera;
    private Godot.Environment _dry, _wet, _of;
    private float _deaf;

    public UnderwaterView()
    {
        (Layer, ProcessPriority) = (-1, 100);                       // under the readouts, and after whoever else changes the air
    }

    public override void _Ready()
    {
        AddChild(_pane = new ColorRect { Material = _look, Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore });
        _pane.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var loop = (AudioStreamOggVorbis)GD.Load<AudioStream>("res://addons/swimming/sounds/under_loop.ogg").Duplicate();
        loop.Loop = true;
        AddChild(_murmur = new AudioStreamPlayer { Stream = loop, VolumeDb = -10f });
    }

    public override void _Process(double delta)
    {
        var camera = GetViewport().GetCamera3D();
        if (camera != _camera) { Dry(); _camera = camera; }
        if (camera == null) return;
        Vector3 eye = camera.GlobalPosition, ahead = -camera.GlobalBasis.Z, up = camera.GlobalBasis.Y, right = camera.GlobalBasis.X;
        // The surface may be just over the lens or just under it: ask a little below
        var water = Waters.At(eye) ?? Waters.At(eye + Vector3.Down * Lens);
        bool touches = false;
        if (water is { Dive: true } here)
        {
            // Where the surface cuts a pane held up before the eye
            Vector2 size = GetViewport().GetVisibleRect().Size;
            float half = Mathf.Tan(Mathf.DegToRad(camera.Fov) * 0.5f) * Lens, wide = half * size.X / size.Y;
            float rise = here.Surface - (eye.Y + ahead.Y * Lens), steep = Mathf.Max(up.Y, 0.05f) * half;
            float line = 0.5f + 0.5f * rise / steep, tilt = -right.Y * wide / steep;
            if (Mathf.Abs(up.Y) < 0.25f) (line, tilt) = (eye.Y < here.Surface ? 2f : -1f, 0f);
            touches = line + Mathf.Abs(tilt) * 0.5f > 0f;
            _look.SetShaderParameter("line", line);
            _look.SetShaderParameter("tilt", tilt);
            _look.SetShaderParameter("air", Air());
        }
        _pane.Visible = touches;
        IsUnder = water is { Dive: true } at && eye.Y < at.Surface;
        if (IsUnder) Wet(); else Dry();
        if (_murmur.Playing != IsUnder) _murmur.Playing = IsUnder;
        Muffle((float)delta);
    }

    private void Wet()
    {
        if (_wet != null && _camera.Environment == _wet) return;
        _dry = _camera.Environment;                 // whatever has been set on the camera, perhaps since last frame
        var air = _dry ?? GetViewport().World3D.Environment;
        if (_wet == null || _of != air)
        {
            (_of, _wet) = (air, air == null ? new() : (Godot.Environment)air.Duplicate());
            (_wet.BackgroundMode, _wet.BackgroundColor) = (Godot.Environment.BGMode.Color, Fog);
            (_wet.FogEnabled, _wet.FogMode, _wet.FogLightColor, _wet.FogLightEnergy, _wet.FogDensity, _wet.FogSkyAffect, _wet.FogAerialPerspective, _wet.FogSunScatter)
                = (true, Godot.Environment.FogModeEnum.Exponential, Fog, 1f, Murk, 1f, 0f, 0f);
            if (_wet.AmbientLightSource != Godot.Environment.AmbientSource.Color)
                (_wet.AmbientLightSource, _wet.AmbientLightColor, _wet.AmbientLightEnergy) = (Godot.Environment.AmbientSource.Color, new(0.3f, 0.6f, 0.65f), 0.7f);
        }
        _camera.Environment = _wet;
    }

    private void Dry()
    {
        if (_wet == null) return;
        if (IsInstanceValid(_camera) && _camera.Environment == _wet) _camera.Environment = _dry;
    }

    private void Muffle(float dt)
    {
        float was = _deaf;
        _deaf = Mathf.MoveToward(_deaf, IsUnder ? 1f : 0f, dt * 5f);
        if (was == _deaf) return;
        foreach (string name in Dulled)
        {
            int bus = AudioServer.GetBusIndex(name);
            if (bus < 0) continue;
            int slot = -1;
            for (int i = 0; i < AudioServer.GetBusEffectCount(bus) && slot < 0; i++) if (AudioServer.GetBusEffect(bus, i) is AudioEffectLowPassFilter) slot = i;
            if (slot < 0) AudioServer.AddBusEffect(bus, new AudioEffectLowPassFilter { Resonance = 0.4f }, slot = 0);
            ((AudioEffectLowPassFilter)AudioServer.GetBusEffect(bus, slot)).CutoffHz = 12000f * Mathf.Pow(DullHz / 12000f, _deaf);
            AudioServer.SetBusEffectEnabled(bus, slot, _deaf > 0f);
        }
    }

    public override void _ExitTree()
    {
        Dry();
        (IsUnder, _deaf) = (false, 0.001f);
        Muffle(1f);
    }

    // Air from somebody's mouth, or out of a crack in the floor. Emitting is the host's to switch
    public static GpuParticles3D Bubbles(int count, float life, float size, float spread)
    {
        var skin = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new(0.75f, 0.95f, 1f, 0.35f), Roughness = 0.05f, MetallicSpecular = 1f,
            RimEnabled = true, Rim = 1f, RimTint = 0.2f,
        };
        return new GpuParticles3D
        {
            Amount = count, Lifetime = life, Emitting = false, LocalCoords = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new(-2f, -1f, -2f), new(4f, life * 1.6f + 2f, 4f)),
            DrawPass1 = new SphereMesh { Radius = size, Height = size * 2f, RadialSegments = 8, Rings = 4, Material = skin },
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = spread, Direction = Vector3.Up, Spread = 25f,
                InitialVelocityMin = 0.4f, InitialVelocityMax = 0.9f, Gravity = new(0f, 0.6f, 0f), ScaleMin = 0.35f, ScaleMax = 1.2f,
                TurbulenceEnabled = true, TurbulenceNoiseStrength = 0.4f, TurbulenceNoiseScale = 2f,
            },
        };
    }
}
