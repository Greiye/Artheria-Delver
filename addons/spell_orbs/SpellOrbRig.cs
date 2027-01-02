using System;
using System.Collections.Generic;
using Godot;

namespace SpellOrbs;

// The orb in hand. While Sonar or Lidar is held all is dark: hold to raise it, let go to use it.
public partial class SpellOrbRig : Node3D
{
    private static readonly Vector3 Low = new(0.3f, 1.1f, -0.35f), High = new(0.2f, 1.5f, -0.5f);

    public OrbKind Held { get; private set; }
    public bool Raised { get; private set; }
    public OrbMana Mana { get; } = new();
    public SonarPulse Sonar { get; } = new();
    public LidarCast Lidar { get; } = new();
    public Func<IReadOnlyList<Vector3>> Foes { get; set; } = () => [];
    public Action<MissileSpell> Cast { get; set; }          // the host flies it: it knows who can be hit

    public Func<string> Hint { get; set; } = () => "";      // the button that uses it

    private MeshInstance3D _orb;
    private readonly StandardMaterial3D _glow = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, RenderPriority = 127 };
    private Label _status;

    public override void _Ready()
    {
        AddChild(Sonar);
        AddChild(Lidar);
        AddChild(_orb = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.07f, Height = 0.14f }, MaterialOverride = _glow, Position = Low, Visible = false });
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(_status = new Label { Visible = false, HorizontalAlignment = HorizontalAlignment.Center });
        _status.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterBottom, Control.LayoutPresetMode.Minsize, 110);
        _status.GrowHorizontal = Control.GrowDirection.Both;
        _status.GrowVertical = Control.GrowDirection.Begin;
    }

    public void Equip(OrbKind orb)
    {
        if (orb == Held) return;
        (Held, Raised) = (orb, false);
        Sonar.Clear();
        Lidar.Clear();
        Sonar.Visible = orb is OrbKind.Sonar or OrbKind.Lidar;
        _orb.Visible = _status.Visible = orb != OrbKind.None;
        _glow.AlbedoColor = orb switch { OrbKind.Sonar => new Color(0.2f, 0.9f, 1f), OrbKind.Lidar => new Color(0.3f, 1f, 0.5f), _ => MissileSpell.Magic.Color };
    }

    public bool Use(Transform3D eyes)
    {
        if (!Mana.Spend(Held)) return false;
        if (Held == OrbKind.Sonar) Sonar.Ping(GlobalPosition + Vector3.Up);
        else if (Held == OrbKind.Lidar) Lidar.Burst(eyes);
        else Cast?.Invoke(MissileSpell.Magic);
        return true;
    }

    public void Tick(float dt, bool pressed, Transform3D eyes)
    {
        Mana.Tick(dt);
        if (Held == OrbKind.None) return;
        if (Raised && !pressed) Use(eyes);
        Raised = pressed;
        _orb.Position = _orb.Position.Lerp(Raised ? High : Low, 1f - Mathf.Exp(-12f * dt));
        Sonar.Tick(dt, Foes());
        Lidar.Tick(dt);
        _status.Text = $"{(Held == OrbKind.Missile ? MissileSpell.Magic.Name : Held)} Orb   Mana {Mana.Now:0}\n{Hint()}";
    }
}
