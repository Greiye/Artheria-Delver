using System.Collections.Generic;
using Godot;

namespace SpellOrbs;

// A full-screen quad: black while shown, but for an expanding ping that lights edges, foes in red
public partial class SonarPulse : MeshInstance3D
{
    public const float Speed = 15f, MaxRange = 40f, Trail = 8f;
    public float Radius { get; private set; } = -1f;       // below 0 with no ping out

    private readonly ShaderMaterial _mat = new();
    private readonly Vector3[] _foes = new Vector3[16];

    public override void _Ready()
    {
        Mesh = new QuadMesh { Size = new Vector2(2f, 2f) };
        ExtraCullMargin = 16384f;
        _mat.Shader = GD.Load<Shader>("res://addons/spell_orbs/sonar.gdshader");
        _mat.RenderPriority = 126;     // under the lidar's dots
        _mat.SetShaderParameter("max_range", MaxRange);
        _mat.SetShaderParameter("trail", Trail);
        _mat.SetShaderParameter("radius", -1f);
        MaterialOverride = _mat;
        Visible = false;
    }

    public void Ping(Vector3 origin)
    {
        Radius = 0f;
        _mat.SetShaderParameter("origin", origin);
    }

    public void Clear()
    {
        Radius = -1f;
        _mat.SetShaderParameter("radius", Radius);
    }

    public void Tick(float dt, IReadOnlyList<Vector3> foes)
    {
        if (Radius < 0f) return;
        Radius += Speed * dt;
        if (Radius > MaxRange + Trail * 2f) { Clear(); return; }
        int count = Mathf.Min(foes.Count, _foes.Length);
        for (int i = 0; i < count; i++) _foes[i] = foes[i];
        _mat.SetShaderParameter("foes", _foes);
        _mat.SetShaderParameter("foe_count", count);
        _mat.SetShaderParameter("radius", Radius);
    }
}
