using System;
using Godot;

// Limited sight: below ground the world goes black past how far the torch carries. It is the engine's own depth fog, so there is
// no extra pass and no ray, and the camera stops drawing at the last thing that could show. Fog is measured from the camera, so
// the camera's distance to the player is added: in third person the range still counts from the character.
// Embers over the braziers and the flare ignore the fog, so there is always something to walk towards.
// Live: turning the "limited-sight" card off puts the map's own environment back at once.
public partial class Chapter1
{
    public const float Landmarks = 80f;         // metres; embers show this far, everything past it is not drawn at all

    public bool SightLimited => _sight != null;
    public float SightRange { get; private set; }       // metres from the character, eased

    private WorldEnvironment _world;
    private Godot.Environment _sight, _plain;   // ours, and the one it stands in for
    private float _plainFar;

    // The first floor is sunlit. The way out widens back to daylight.
    private void SightTick(float dt)
    {
        bool below = Now is Phase.Floor2 or Phase.Golem or Phase.Gold or Phase.Floor3;
        if (!below || !SystemRegistry.IsOn("limited-sight")) { SightOff(); return; }
        _world ??= GetParent().GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
        if (_world?.Environment == null) return;

        float climbed = Now == Phase.Floor3 ? Mathf.Clamp((At.Z - 74f) / 38f, 0f, 1f) : 0f;
        float want = Chapter1Rules.SightRange(TorchBurn, climbed);
        bool fresh = _sight == null;
        if (fresh) _plainFar = Player.Camera.Camera.Far;
        if (_world.Environment != _sight) SightOn();    // also when the tavern has put its own back since
        SightRange = fresh ? want : Mathf.Lerp(SightRange, want, 1f - Mathf.Exp(-3f * dt));

        var camera = Player.Camera.Camera;
        float behind = camera.GlobalPosition.DistanceTo(Player.GlobalPosition + Vector3.Up * 1.4f);
        foreach (var air in Darkened)
        {
            air.FogDepthBegin = behind + SightRange * 0.4f;
            air.FogDepthEnd = behind + SightRange;
        }
        camera.Far = SceneTuning.GraphicsSettings.Within(Mathf.Max(Landmarks, behind + SightRange));
    }

    private void SightOn()
    {
        _plain = _world.Environment;
        _sight = (Godot.Environment)_plain.Duplicate();
        _sight.BackgroundMode = Godot.Environment.BGMode.Color;
        _sight.BackgroundColor = Colors.Black;
        foreach (var air in Darkened)
        {
            air.FogEnabled = true;
            air.FogMode = Godot.Environment.FogModeEnum.Depth;
            air.FogLightColor = Colors.Black;
            air.FogSunScatter = 0f;
            air.FogDensity = 1f;
            air.FogDepthCurve = 1f;
        }
        _world.Environment = _sight;
    }

    // The caves put their own air on the camera (Chapter1.Caves), and a camera's air wins over the map's, so it goes dark too.
    private Godot.Environment[] Darkened => [_sight, _lowerAir, _ascentAir];

    private void SightOff()
    {
        if (_sight == null) return;
        if (IsInstanceValid(_world) && _world.Environment == _sight) _world.Environment = _plain;
        if (IsInstanceValid(Player) && IsInstanceValid(Player.Camera?.Camera)) Player.Camera.Camera.Far = _plainFar;
        (_lowerAir.FogEnabled, _ascentAir.FogEnabled) = (false, false);
        (_sight, _plain) = (null, null);
    }

    // Seen through the dark
    private static StandardMaterial3D Beacon(Color color) => new()
    {
        AlbedoColor = color, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, DisableFog = true,
    };

    private void MakeEmbers()
    {
        var mesh = new SphereMesh { Radius = 0.11f, Height = 0.26f, RadialSegments = 8, Rings = 4, Material = Beacon(new(1f, 0.62f, 0.25f)) };
        foreach (var at in _braziers)
            if (at.Y < 0f) AddChild(new MeshInstance3D { Name = "Ember", Position = at, Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
