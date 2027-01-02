using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// What a body shows of what is going on with it: flames, drips, frost, ice, sparks. Nothing is made until there is something to show.
[GlobalClass]
public partial class StatusLook : Node3D
{
    public Combatant Fighter { get; init; }

    private static Shader _skin;
    private ShaderMaterial _coat;
    private CpuParticles3D _flames, _drips, _sparks;
    private OmniLight3D _glow;
    private AnimationPlayer[] _still;
    private bool _coated;
    private float _spark;

    public bool Coated => _coated;
    public bool Alight => _flames is { Emitting: true };

    public static StatusLook On(Combatant fighter)
    {
        var look = new StatusLook { Fighter = fighter, Name = "StatusLook" };
        fighter.AddChild(look);
        return look;
    }

    public override void _Process(double delta)
    {
        var f = Fighter;
        bool alive = f.IsAlive, burns = alive && f.Burning > 0f;
        if (burns && _flames == null)
        {
            // Tongues of flame off the outside of the body, yellow at the root and red at the tip
            AddChild(_flames = CombatFx.Sparks(CombatFx.Fire, 110, 0.5f, 0.2f));
            (_flames.Gravity, _flames.EmissionShape, _flames.EmissionRingAxis) = (Vector3.Up * 5f, CpuParticles3D.EmissionShapeEnum.Ring, Vector3.Up);
            (_flames.EmissionRingInnerRadius, _flames.EmissionRingRadius, _flames.EmissionRingHeight) = (0.16f, 0.3f, f.Height * 0.8f);
            ((QuadMesh)_flames.Mesh).Size = new(0.15f, 0.34f);
            _flames.ColorRamp = new Gradient { Offsets = [0f, 0.3f, 0.7f, 1f], Colors = [new(1f, 0.8f, 0.3f), new(1f, 0.5f, 0.08f), new(0.85f, 0.18f, 0.03f, 0.7f), new(0.3f, 0.08f, 0.04f, 0f)] };
            AddChild(_glow = new OmniLight3D { LightColor = CombatFx.Fire, OmniRange = 4f, ShadowEnabled = false });
        }
        if (_flames != null)
        {
            _flames.Emitting = burns;
            _glow.LightEnergy = burns ? 1.6f + 0.5f * Mathf.Sin(Time.GetTicksMsec() * 0.021f) + 0.3f * Mathf.Sin(Time.GetTicksMsec() * 0.047f) : 0f;
            _glow.Visible = burns;
            _flames.Position = _glow.Position = Vector3.Up * f.Height * 0.5f;
        }

        bool drips = alive && f.Wet > 0.15f && f.Frozen <= 0f;
        if (drips && _drips == null)
        {
            AddChild(_drips = CombatFx.Sparks(new(0.6f, 0.75f, 0.9f), 14, 0.55f, 0.035f));
            (_drips.Gravity, _drips.EmissionShape, _drips.EmissionBoxExtents, _drips.DampingMin, _drips.DampingMax) = (Vector3.Down * 9f, CpuParticles3D.EmissionShapeEnum.Box, new(0.25f, 0.4f, 0.2f), 0f, 0f);
        }
        if (_drips != null) (_drips.Emitting, _drips.Position) = (drips, Vector3.Up * f.Height * 0.6f);

        bool jolts = alive && f.Shocked > 0f;
        if (jolts && (_spark -= (float)delta) <= 0f)
        {
            _spark = 0.06f;
            Vector3 mid = Area.Middle(f);
            Vector3 Off() => new((float)GD.RandRange(-0.35, 0.35), (float)GD.RandRange(-0.8, 0.7), (float)GD.RandRange(-0.35, 0.35));
            CombatFx.Beam(this, mid + Off(), mid + Off(), new(0.65f, 0.85f, 1f), 0.1f, 0.012f);
        }

        Coat(f.ShowsWet ? 0f : f.Wet, f.Chilled, f.Frozen > 0f);
        Hold(f.Frozen > 0f);
    }

    private readonly List<MeshInstance3D> _on = new();

    private void Coat(float wet, float cold, bool ice)
    {
        bool any = wet > 0.02f || cold > 0.02f || ice;
        if (!any)
        {
            if (!_coated) return;
            _coated = false;
            foreach (var mesh in _on) if (IsInstanceValid(mesh) && mesh.MaterialOverlay == _coat) mesh.MaterialOverlay = null;
            _on.Clear();
            return;
        }
        if (!_coated)
        {
            _coated = true;
            _coat ??= new ShaderMaterial { Shader = _skin ??= new Shader { Code = Skin } };
            // The body and its clothes, not what it holds
            foreach (var node in Fighter.Body.FindChildren("*", "MeshInstance3D", true, false))
                if (node is MeshInstance3D { Skin: not null, MaterialOverlay: null } mesh) { mesh.MaterialOverlay = _coat; _on.Add(mesh); }
        }
        _coat.SetShaderParameter("wet", wet);
        _coat.SetShaderParameter("cold", cold);
        _coat.SetShaderParameter("ice", ice ? 1f : 0f);
    }

    // Frozen in the middle of whatever it was doing
    private void Hold(bool still)
    {
        if (still == (_still != null)) return;
        if (still)
        {
            var found = new List<AnimationPlayer>();
            foreach (var node in Fighter.Body.FindChildren("*", "AnimationPlayer", true, false)) if (node is AnimationPlayer { Active: true } anim) { anim.Active = false; found.Add(anim); }
            _still = found.ToArray();
            return;
        }
        foreach (var anim in _still) if (IsInstanceValid(anim)) anim.Active = true;
        _still = null;
    }

    private const string Skin = """
        shader_type spatial;
        render_mode blend_mix, depth_draw_never, cull_back;
        uniform float wet = 0.0;
        uniform float cold = 0.0;
        uniform float ice = 0.0;
        varying vec3 at;

        float hash(vec3 p) { return fract(sin(dot(p, vec3(12.99, 78.23, 37.72))) * 43758.55); }
        float noise(vec3 p) {
            vec3 i = floor(p), f = smoothstep(0.0, 1.0, fract(p));
            return mix(mix(mix(hash(i), hash(i + vec3(1,0,0)), f.x), mix(hash(i + vec3(0,1,0)), hash(i + vec3(1,1,0)), f.x), f.y),
                mix(mix(hash(i + vec3(0,0,1)), hash(i + vec3(1,0,1)), f.x), mix(hash(i + vec3(0,1,1)), hash(i + vec3(1,1,1)), f.x), f.y), f.z);
        }

        void vertex() { at = VERTEX; }

        void fragment() {
            float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 2.0);
            float grain = noise(at * 22.0) * 0.6 + noise(at * 60.0) * 0.4;
            float frost = smoothstep(1.0 - cold * 0.75, 1.15 - cold * 0.45, grain + rim * 0.35) * step(0.01, cold);
            float soaked = wet * 0.38 * (1.0 - frost);
            vec3 white = vec3(0.82, 0.92, 1.0);
            float solid = ice * (0.45 + 0.4 * rim);
            float a = clamp(max(max(frost * 0.8, soaked), solid), 0.0, 0.92);
            float pale = max(frost, ice);
            ALBEDO = mix(vec3(0.015, 0.02, 0.03), mix(white, vec3(0.45, 0.72, 0.95), ice * (1.0 - rim)), pale);
            ROUGHNESS = mix(0.12, mix(0.75, 0.08, ice), pale);
            SPECULAR = 0.7;
            ALPHA = a;
        }
        """;
}
