using Godot;

namespace ParkourClasses;

// A tied sword's line: from the forearm to its pommel while it is held, and to the sword itself while it is out of the hand
// and being hauled back (SteeredWeapon.Tied, ClassController.ReelTime).
public partial class SwordArms
{
    private readonly MeshInstance3D[] _cord = new MeshInstance3D[8];
    private Node3D _loose;
    private Vector3 _thrown, _lands;
    private float _hauled;
    private int _wrist = -1;

    public bool Hauling => IsInstanceValid(_loose);
    public Vector3 Loose => _loose.GlobalPosition;

    // Out of the hand: it swings out to the end of its line and comes back
    public void Haul()
    {
        if (Mesh == null || Hauling) return;
        var body = Sword.Fighter.Body;
        _loose = Sword.Kind.Model();
        _loose.TopLevel = true;
        AddChild(_loose);
        _loose.GlobalTransform = Mesh.GlobalTransform.Orthonormalized();
        _thrown = _loose.GlobalPosition;
        _lands = body.GlobalPosition + body.GlobalBasis.X * (Left ? -1.5f : 1.5f) - body.GlobalBasis.Z * 0.6f + Vector3.Up * 0.05f;
        _hauled = 0f;
    }

    private void Line(float delta)
    {
        if (_cord[0] == null)
        {
            var paint = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.06f, 0.05f), Roughness = 0.9f };
            var rope = new CylinderMesh { TopRadius = 0.008f, BottomRadius = 0.008f, Height = 1f, RadialSegments = 5, Rings = 0 };
            for (int i = 0; i < _cord.Length; i++) AddChild(_cord[i] = new MeshInstance3D { Mesh = rope, MaterialOverride = paint, TopLevel = true, Visible = false });
        }
        if (_wrist < 0)
            for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(Left ? "LeftForeArm" : "RightForeArm")) _wrist = i;
        if (Hauling)
        {
            _hauled += delta / ClassController.ReelTime;
            if (_hauled >= 1f || !Sword.Fighter.IsAlive) { _loose.QueueFree(); _loose = null; }
            else
            {
                // Out and down for a third of the time, then hauled in
                float t = _hauled;
                _loose.GlobalPosition = t < 0.35f
                    ? _thrown.Lerp(_lands, t / 0.35f) + Vector3.Up * 2f * (t / 0.35f) * (1f - t / 0.35f)
                    : _lands.Lerp(Mesh.GlobalPosition, Mathf.SmoothStep(0f, 1f, (t - 0.35f) / 0.65f)) + Vector3.Up * Mathf.Sin((t - 0.35f) / 0.65f * Mathf.Pi) * 0.5f;
                _loose.Rotate(Vector3.Up, delta * 9f);
            }
        }
        bool shown = _wrist >= 0 && Sword.Kind.Tied && (Sword.Drawn || Hauling) && Skeleton.IsVisibleInTree();
        foreach (var piece in _cord) piece.Visible = shown;
        if (!shown) return;
        Vector3 from = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_wrist).Origin;
        var sword = Hauling ? _loose : Mesh;
        Vector3 to = sword.GlobalTransform * (Vector3.Back * 0.12f);      // the pommel
        float sag = Hauling ? 0.05f : 0.18f;
        Vector3 At(float t) => from.Lerp(to, t) + Vector3.Down * sag * 4f * t * (1f - t);
        for (int i = 0; i < _cord.Length; i++)
        {
            Vector3 a = At(i / (float)_cord.Length), way = At((i + 1) / (float)_cord.Length) - a;
            _cord[i].Visible = way.LengthSquared() > 1e-6f;
            if (_cord[i].Visible) _cord[i].GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, way.Normalized())) * Basis.FromScale(new Vector3(1f, way.Length(), 1f)), a + way * 0.5f);
        }
    }
}
