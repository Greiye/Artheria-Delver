using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// What a tent looks like and what one bumps into. The cloth is never see-through: to look in, the cutaway takes the roof and the near wall
// away. As a preview it has no body and is all green or red.
public partial class TentModel : Node3D
{
    private const float Thick = 0.08f, Eaves = 0.03f, Flare = 0.07f, Sag = 0.05f;     // m; of the distance to the middle; m
    private const float CutTime = 0.35f;        // s

    public TentKind Kind { get; init; }
    public bool Preview { get; init; }
    public StaticBody3D Body { get; private set; }
    private MeshInstance3D _cloth;
    public bool Open { get; private set; }      // the cutaway is on, or on its way
    public float Cut { get; private set; }      // how far, 0 to 1

    private ShaderMaterial _canvas;
    private StandardMaterial3D _mark;
    private Material _beam;
    private Node3D _bed;

    public override void _Ready()
    {
        _canvas = Cloth(Colors.White, Kind.Worn);
        _canvas.SetShaderParameter("seams", 1f);
        _canvas.SetShaderParameter("hem", Kind.Look == TentLook.Worn ? 0.6f : 0.4f);
        _canvas.SetShaderParameter("top", Kind.Top);
        _canvas.SetShaderParameter("keep", Kind.Look == TentLook.Worn ? 1.5f : Kind.Wall - 0.03f);
        _mark = new() { Roughness = 1f };
        _beam = Wood("beam");
        Canvas();
        Timber();
        if (Preview) return;
        _floor = Box(new(0f, 0.01f, 0f), new(Kind.Floor.X - 0.05f, 0.02f, Kind.Floor.Y - 0.05f), Wood("earth"));
        Walls();
    }

    public static ShaderMaterial Cloth(Color color, float worn)
    {
        var cloth = new ShaderMaterial { Shader = GD.Load<Shader>("res://demo/camping/canvas/canvas.gdshader") };
        cloth.SetShaderParameter("cloth", GD.Load<Texture2D>("res://demo/camping/canvas/canvas.png"));
        cloth.SetShaderParameter("tint", color);
        cloth.SetShaderParameter("worn", worn);
        return cloth;
    }

    private Material Wood(string name) => Preview ? _mark : GD.Load<Material>($"{OpenWorld.Folder}/textures/{name}.tres");

    public void Tint(bool fits)
    {
        Color color = fits ? new(0.3f, 0.9f, 0.4f) : new(0.95f, 0.28f, 0.22f);
        _mark.AlbedoColor = color;
        _canvas.SetShaderParameter("mark", color with { A = 0.6f });
    }

    // ---------- the cutaway ----------
    // Away with the roof and the wall on the camera's side, or back again
    public void CutAway(bool on) => Open = on;

    public override void _Process(double delta)
    {
        if (!Open && Cut <= 0f) return;
        Cut = Mathf.MoveToward(Cut, Open ? 1f : 0f, (float)delta / CutTime);
        if (GetViewport().GetCamera3D() is { } camera)
        {
            Vector3 way = GlobalBasis.Inverse() * camera.GlobalBasis.Z;
            if (new Vector2(way.X, way.Z) is var flat && flat.LengthSquared() > 0.0001f) _canvas.SetShaderParameter("toward", flat.Normalized());
        }
        _canvas.SetShaderParameter("cut", Mathf.SmoothStep(0f, 1f, Cut));
        // The cut-away canvas casts no shadow either, or the roof's shadow would stay on the ground
        if (_cloth is { } canvas) canvas.CastShadow = Cut > 0.01f ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
        foreach (var peg in _pegs) foreach (var line in peg.Rope.GetChildren()) ((Node3D)line).Visible = Cut < 0.5f;      // they would hang on nothing
    }

    // ---------- setting up and packing ----------
    // How far each part is, 0 to 1. All at 1 is the tent as it stands. CampWork moves them
    private sealed record Part(Node3D Node, Transform3D Rest);
    private sealed record Peg(Vector3 At, MeshInstance3D Rope, Part Pin);
    private readonly List<(Vector3 Foot, List<Part> Parts)> _poles = new();
    private readonly List<Peg> _pegs = new();
    private MeshInstance3D _floor, _ridge;
    private Node3D _roll;
    private float _unrolled = 1f, _raised = 1f;

    public int Poles => _poles.Count;
    public int Pegs => _pegs.Count;
    public Vector3 PoleFoot(int i) => _poles[i].Foot;
    public Vector3 PegAt(int i) => _pegs[i].At;
    public static float Lies(Vector3 foot) => foot.Z > 0.1f ? -1f : 1f;        // which way along Z a pole lies before it is raised

    // The canvas on the ground, from the door to the back
    public float Unrolled
    {
        get => _unrolled;
        set
        {
            _unrolled = value;
            if (value < 1f && _roll == null) AddChild(_roll = Rolled(Kind));
            if (value >= 1f) { _roll?.QueueFree(); _roll = null; }
            if (_roll != null) (_roll.Position, _roll.Scale) = (new(0f, RollSize, RollAt), new Vector3(1f, 1f - 0.6f * value, 1f - 0.6f * value));
            foreach (var (_, parts) in _poles) foreach (var part in parts) part.Node.Visible = value >= 1f;
            if (_ridge != null) _ridge.Visible = value >= 1f;
            Spread();
        }
    }
    public float RollAt => Kind.Out.Y * (1f - 2f * _unrolled);
    public float RollSize => (Kind == TentKind.Small ? 0.24f : 0.3f) * (1f - 0.6f * _unrolled);

    // The canvas from flat on the ground to its full height
    public float Raised { get => _raised; set { _raised = value; Spread(); } }

    private void Spread()
    {
        float deep = Mathf.Max(_unrolled, 0.001f);
        Vector3 front = Vector3.Back * Kind.Out.Y * (1f - deep);
        if (GetNodeOrNull<Node3D>("Canvas") is { } cloth) (cloth.Scale, cloth.Position) = (new(1f, Mathf.Lerp(0.02f, 1f, _raised), deep), front + Vector3.Up * 0.03f * (1f - _raised));
        (_floor.Scale, _floor.Position) = (new(1f, 1f, deep), front + Vector3.Up * 0.01f);
        if (_ridge != null) _ridge.Position = _ridge.Position with { Y = Mathf.Lerp(0.08f, Kind.Top, _raised) };
    }

    // A pole from lying to upright, turning about its foot
    public void SetPole(int i, float up)
    {
        var (foot, parts) = _poles[i];
        var turn = new Transform3D(Basis.Identity, foot) * new Transform3D(new Basis(Vector3.Right, Lies(foot) * Mathf.DegToRad(88f) * (1f - up)), Vector3.Zero) * new Transform3D(Basis.Identity, -foot);
        foreach (var part in parts) part.Node.Transform = turn * part.Rest;
    }

    // A peg from standing in the hole to driven in. Its rope is there with it
    public void SetPeg(int i, float driven)
    {
        var peg = _pegs[i];
        peg.Rope.Visible = peg.Pin.Node.Visible = driven > 0f;
        peg.Pin.Node.Transform = peg.Pin.Rest.Translated(Vector3.Up * 0.16f * (1f - driven));
    }

    public void SetBed(float laid)
    {
        if (_bed == null) return;
        _bed.Visible = laid > 0f;
        float deep = Mathf.Max(laid, 0.02f);
        (_bed.Scale, _bed.Position) = (new(1f, Kind.BedName == "bedroll" ? 1f : deep, deep), Kind.BedAt + Vector3.Forward * Kind.BedSize.Y * 0.5f * (1f - deep));
    }

    // ---------- the canvas ----------
    private SurfaceTool _sheets;
    private readonly List<Vector3> _above = new();      // what slopes, for the body

    // A piece of cloth from seam to seam: u goes across it and v up
    private void Sheet(Func<float, float, Vector3> at, int across, int up, Color color, bool above = false)
    {
        float wide = at(0f, 0f).DistanceTo(at(1f, 0f)), tall = at(0f, 0f).DistanceTo(at(0f, 1f));
        _sheets.SetColor(color.SrgbToLinear());
        for (int i = 0; i < across; i++) for (int j = 0; j < up; j++)
            foreach (var (a, b) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
            {
                float u = (i + a) / (float)across, v = (j + b) / (float)up;
                _sheets.SetSmoothGroup(uint.MaxValue);
                _sheets.SetUV(new(u * wide, v * tall));
                _sheets.SetUV2(new(u, 0f));
                _sheets.AddVertex(at(u, v));
                if (above) _above.Add(at(u, v));
            }
    }

    private void Canvas()
    {
        _sheets = new SurfaceTool();
        _sheets.Begin(Mesh.PrimitiveType.Triangles);
        if (Kind.Look == TentLook.Worn) AFrame(); else Round();
        _sheets.GenerateNormals();
        AddChild(_cloth = new MeshInstance3D { Name = "Canvas", Mesh = _sheets.Commit(), MaterialOverride = _canvas });
        _sheets = null;
    }

    // The corners of the wall, from the left of the door round by the right
    private Vector3[] Corners()
    {
        float x = Kind.Out.X, z = Kind.Out.Y, a = x - Kind.Bevel, b = z - Kind.Bevel;
        return [new(-a, 0f, z), new(a, 0f, z), new(x, 0f, b), new(x, 0f, -b), new(a, 0f, -z), new(-a, 0f, -z), new(-x, 0f, -b), new(-x, 0f, b)];
    }

    // The bell and the striped one: a wall that flares out at the foot, and a roof up to the point or the ridge
    private void Round()
    {
        bool striped = Kind.Look == TentLook.Striped;
        float wall = Kind.Wall, door = Kind.Door * 0.5f, z = Kind.Out.Y, wide = striped ? 0.6f : 1.7f;
        var corners = Corners();
        Vector3 Ridge(Vector3 at)
        {
            float end = Mathf.Clamp(at.Z, -Kind.Ridge, Kind.Ridge), low = Kind.Ridge > 0f ? 0.12f * (1f - Mathf.Pow(end / Kind.Ridge, 2f)) : 0f;
            return new(0f, Kind.Top - low, end);
        }
        int n = 0;
        void Panel(Vector3 from, Vector3 to, bool doorway = false)
        {
            Color color = n++ % 2 == 0 ? Kind.Canvas : striped ? Kind.Trim : Kind.Canvas.Lerp(Kind.Trim, 0.35f);
            Vector3 Low(float u, float more) => from.Lerp(to, u) * (1f + more);
            if (!doorway) Sheet((u, v) => Low(u, Flare * (1f - v) * (1f - v)) + Vector3.Up * wall * v, 1, 3, color);
            Sheet((u, v) => (Low(u, Eaves) + Vector3.Up * (wall - 0.02f)).Lerp(Ridge(from.Lerp(to, u)), v) + Vector3.Down * Sag * Mathf.Sin(Mathf.Pi * v), 1, 3, color, true);
            // What hangs over the wall: arches on the striped one, a plain band on the bell
            float Hangs(float u) => striped ? 0.08f + 0.24f * Mathf.Pow(Mathf.Abs(2f * u - 1f), 2.5f) : 0.2f;
            Sheet((u, v) => Low(u, Eaves + 0.008f) + Vector3.Up * (wall - 0.01f - Hangs(u) * (1f - v)), striped ? 8 : 1, 1, striped ? Kind.Canvas : Kind.Trim);
        }
        void Edge(Vector3 from, Vector3 to)
        {
            int panels = Mathf.Max(1, Mathf.RoundToInt(from.DistanceTo(to) / wide));
            for (int i = 0; i < panels; i++) Panel(from.Lerp(to, i / (float)panels), from.Lerp(to, (i + 1f) / panels));
        }
        Edge(corners[0], new(-door, 0f, z));
        Panel(new(-door, 0f, z), new(door, 0f, z), true);
        Edge(new(door, 0f, z), corners[1]);
        for (int i = 1; i < 8; i++) Edge(corners[i], corners[(i + 1) % 8]);
        Flaps(wall - 0.12f, z);
    }

    // Two slopes down to the ground, patched, with an end wall at the back and a slit for a door
    private void AFrame()
    {
        float x = Kind.Out.X, z = Kind.Out.Y, top = Kind.Top, door = Kind.Door * 0.5f, over = z + 0.14f;
        float High(float along) => top - 0.1f * (1f - Mathf.Pow(along / over, 2f));
        float Ragged(float along) => 0.05f * Mathf.Sin(along * 7.3f) + 0.03f * Mathf.Sin(along * 17f + 1f);
        foreach (float side in new[] { -1f, 1f })
        {
            Vector3 Slope(float along, float v) => new Vector3(side * (x * (1f - v) + Ragged(along) * (1f - v)), High(along) * v, along)
                + new Vector3(-side * 0.8f, -0.5f, 0f) * 0.09f * Mathf.Sin(Mathf.Pi * v) * (1f - Mathf.Pow(along / over, 2f));
            for (int i = 0; i < 3; i++)
            {
                float from = Mathf.Lerp(-over, over, i / 3f), to = Mathf.Lerp(-over, over, (i + 1f) / 3f);
                Sheet((u, v) => Slope(Mathf.Lerp(from, to, u), v), 2, 4, i == 1 ? Kind.Canvas.Lerp(Kind.Trim, 0.25f) : Kind.Canvas, true);
            }
            foreach (var (along, high, size) in new[] { (-0.75f * side, 0.3f, 0.34f), (0.55f, 0.56f + 0.06f * side, 0.26f) })
                Sheet((u, v) => Slope(along + (u - 0.5f) * size, high + (v - 0.5f) * size / top) + new Vector3(side, 0.65f, 0f) * 0.016f, 1, 1, Kind.Trim);
            // The front, from the slit to the slope
            float tall = top * (1f - door / x);
            Sheet((u, v) => new(side * Mathf.Lerp(door, x * (1f - v * tall / top), u), v * tall, z), 2, 3, Kind.Canvas, true);
        }
        Sheet((u, v) => new(x * (1f - v) * (2f * u - 1f), v * top, -z), 2, 4, Kind.Canvas, true);
        Flaps(top * (1f - door / x), z);
    }

    // The two halves of the door, tied back
    private void Flaps(float tall, float z)
    {
        foreach (float side in new[] { -1f, 1f })
            Sheet((u, v) =>
            {
                float loose = 1f - v, foot = Kind.Look == TentLook.Worn ? 0f : Flare * loose * loose;
                return new(side * (Kind.Door * 0.5f * (1f + foot) + (u * 0.42f - 0.06f) * loose), v * tall + 0.01f, z * (1f + foot) + 0.03f + 0.22f * Mathf.Sin(u * Mathf.Pi * 0.75f) * loose);
            }, 3, 3, Kind.Canvas.Lerp(Kind.Trim, 0.5f));
    }

    private void Timber()
    {
        float x = Kind.Out.X, z = Kind.Out.Y, door = Kind.Door * 0.5f;
        void Upright(Vector3 foot, Vector3 head, float thick, Node3D more = null)
        {
            var parts = new List<Part> { Kept(Pole(foot, head, thick, _beam)) };
            if (more != null) { AddChild(more); parts.Add(Kept(more)); }
            _poles.Add((foot, parts));
        }
        MeshInstance3D Knob(Vector3 at, float size) => new() { Mesh = new SphereMesh { Radius = size, Height = size * 2f, RadialSegments = 8, Rings = 4 }, MaterialOverride = _beam, Position = at };
        foreach (float side in new[] { -1f, 1f }) if (!Kind.Pavilion) Upright(new(side * door, 0f, z - 0.04f), new(side * door, Kind.Look == TentLook.Worn ? Kind.RoofAt(new(door, 0f)) : Kind.Wall, z - 0.04f), 0.03f);
        if (Kind.Pavilion)
        {
            Upright(Vector3.Zero, Vector3.Up * (Kind.Top + 0.3f), 0.07f, Knob(Vector3.Up * (Kind.Top + 0.34f), 0.11f));
            foreach (float side in new[] { -1f, 1f }) foreach (float end in new[] { -1f, 1f })
            {
                Vector3 foot = new(side * (x - Kind.Bevel * 0.5f - 0.05f), 0f, end * (z - Kind.Bevel * 0.5f - 0.05f));
                Upright(foot, foot + Vector3.Up * Kind.Wall, 0.045f);
            }
        }
        else
        {
            bool worn = Kind.Look == TentLook.Worn;
            float half = worn ? z + 0.3f : Kind.Ridge + 0.05f;
            _ridge = Pole(new(0f, Kind.Top, half), new(0f, Kind.Top, -half), 0.035f, _beam);
            void OnRidge(Node3D node) { AddChild(node); node.Reparent(_ridge); }
            if (worn) foreach (float side in new[] { -1f, 1f })
            {
                // The ends of the two front poles, crossed over the ridge
                var end = Pole(new(-side * 0.12f, Kind.Top - 0.16f, z + 0.17f), new(side * 0.16f, Kind.Top + 0.27f, z + 0.17f), 0.03f, _beam);
                end.Reparent(_ridge);
            }
            else foreach (float end in new[] { -1f, 1f }) OnRidge(Knob(new(0f, Kind.Top + 0.1f, end * Kind.Ridge), 0.07f));
            // Behind what can be furnished, leaning in to the end of the ridge
            Upright(new(0f, 0f, worn ? -z + 0.05f : -z + 0.25f), new(0f, Kind.Top + (worn ? 0.22f : 0f), worn ? -z + 0.05f : -Kind.Ridge), 0.035f);
        }
        // Ropes and pegs, round the tent from the right of the door
        foreach (var (side, end) in new[] { (1f, 1f), (1f, -1f), (-1f, -1f), (-1f, 1f) })
        {
            Vector3 In(float a, float high, float b) => new(side * a, high, end * b);
            Vector3 peg;
            Vector3[] from;
            if (Kind.Look == TentLook.Worn) (peg, from) = (In(x + 0.6f, 0f, z + 0.35f), [In(x * 0.42f, Kind.Top * 0.58f, z - 0.05f)]);
            else
            {
                float mid = Kind.Bevel * 0.5f, off = 0.75f;
                (peg, from) = (In(x - mid + off, 0f, z - mid + off), [In(x, Kind.Wall, z - Kind.Bevel), In(x - Kind.Bevel, Kind.Wall, z)]);
            }
            var rope = new MeshInstance3D();
            AddChild(rope);
            var hemp = Preview ? _mark : Hemp;
            foreach (var high in from) Pole(high, peg + Vector3.Up * 0.1f, 0.011f, hemp, rope);
            _pegs.Add(new(peg, rope, Kept(Pole(peg - new Vector3(0f, 0.05f, 0f), peg + new Vector3(side * 0.05f, 0.18f, 0f), 0.025f, _beam))));
        }
    }

    private static StandardMaterial3D _hemp;
    public static StandardMaterial3D Hemp => _hemp ??= new() { AlbedoColor = new(0.66f, 0.58f, 0.44f), Roughness = 1f };

    private static Part Kept(Node3D node) => new(node, node.Transform);

    private MeshInstance3D Pole(Vector3 from, Vector3 to, float thick, Material of, Node3D on = null)
    {
        Vector3 way = to - from;
        var turn = Mathf.Abs(way.Normalized().Dot(Vector3.Up)) > 0.999f ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, way.Normalized()));
        var pole = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = thick, BottomRadius = thick, Height = way.Length(), RadialSegments = 6, Rings = 0 }, MaterialOverride = of, Transform = new(turn, (from + to) * 0.5f) };
        (on ?? this).AddChild(pole);
        return pole;
    }

    private MeshInstance3D Box(Vector3 at, Vector3 size, Material of, Node3D on = null)
    {
        var box = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = of, Position = at };
        (on ?? this).AddChild(box);
        return box;
    }

    // ---------- the body ----------
    private void Walls()
    {
        float wall = Kind.Wall, door = Kind.Door * 0.5f, z = Kind.Out.Y;
        AddChild(Body = new StaticBody3D { Name = "Body" });
        Body.SetMeta("surface", "straw");       // soft: an arrow sticks in it
        void Solid(Vector3 from, Vector3 to)
        {
            Vector3 way = to - from;
            Body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(way.Length(), wall, Thick) }, Position = (from + to) * 0.5f + Vector3.Up * wall * 0.5f, Rotation = new(0f, Mathf.Atan2(-way.Z, way.X), 0f) });
        }
        if (Kind.Look == TentLook.Worn)
        {
            float wide = Kind.Out.X * (1f - wall / Kind.Top);       // as far as the slope lets a wall this high
            Solid(new(-wide, 0f, -z), new(wide, 0f, -z));
            foreach (float side in new[] { -1f, 1f }) Solid(new(side * door, 0f, z), new(side * wide, 0f, z));
        }
        else
        {
            var corners = Corners();
            Solid(corners[0], new(-door, 0f, z));
            Solid(new(door, 0f, z), corners[1]);
            for (int i = 1; i < 8; i++) Solid(corners[i], corners[(i + 1) % 8]);
        }
        if (Kind.Pavilion) Body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.07f, Height = wall }, Position = Vector3.Up * wall * 0.5f });
        Body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = [.. _above], BackfaceCollision = true } });
    }

    // ---------- the bed ----------
    public bool HasBed
    {
        get => _bed != null;
        set
        {
            if (value == HasBed) return;
            if (!value) { _bed.QueueFree(); _bed = null; return; }
            AddChild(_bed = new Node3D { Name = "Bed", Position = Kind.BedAt });
            if (Kind.BedName == "bedroll") Bedroll();
            else
            {
                var model = GD.Load<PackedScene>("res://addons/building_module/props/kaykit-bed_decorated.glb").Instantiate<Node3D>();
                model.Scale = Vector3.One * 0.5f;
                model.Position = -PackKind.Around(model).GetCenter() with { Y = 0f };
                _bed.AddChild(model);
                var body = new StaticBody3D { Name = "Body" };
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(Kind.BedSize.X, 0.45f, Kind.BedSize.Y) }, Position = Vector3.Up * 0.225f });
                _bed.AddChild(body);
            }
        }
    }

    // A quilted mat with a leather foot, the blanket folded back at the head, and a rolled one for a pillow
    private void Bedroll()
    {
        var size = Kind.BedSize;
        Material mat = Cloth(new(0.58f, 0.5f, 0.38f), 0.5f), fold = Cloth(new(0.8f, 0.74f, 0.62f), 0.35f), leather = Cloth(new(0.4f, 0.24f, 0.16f), 0.5f);
        Box(new(0f, 0.05f, 0f), new(size.X, 0.07f, size.Y), mat, _bed);
        Box(new(0f, 0.095f, 0.16f), new(size.X + 0.05f, 0.05f, size.Y * 0.62f), mat, _bed);
        Box(new(0f, 0.105f, -size.Y * 0.14f), new(size.X + 0.06f, 0.06f, 0.3f), fold, _bed);
        Box(new(0f, 0.1f, size.Y * 0.44f), new(size.X + 0.07f, 0.07f, size.Y * 0.12f), leather, _bed);
        var roll = new Node3D { Position = new(0f, 0.16f, -size.Y * 0.4f) };
        _bed.AddChild(roll);
        foreach (var (thick, wide, at, of) in new[] { (0.09f, size.X * 0.9f, 0f, fold), (0.095f, 0.04f, -0.18f, leather), (0.095f, 0.04f, 0.18f, leather) })
            roll.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = thick, BottomRadius = thick, Height = wide, RadialSegments = 8, Rings = 0 }, MaterialOverride = of, Position = new(at, 0f, 0f), RotationDegrees = new(0f, 0f, 90f) });
    }

    // Rolled up, for the pack and the stall
    public static Node3D Rolled(TentKind kind)
    {
        float wide = kind == TentKind.Small ? 0.6f : 0.9f, thick = kind == TentKind.Small ? 0.24f : 0.3f;
        var roll = new Node3D();
        void Tube(float radius, float length, float at, Material of)
            => roll.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 12 }, MaterialOverride = of, Position = new(at, 0f, 0f), RotationDegrees = new(0f, 0f, 90f) });
        Tube(thick, wide, 0f, Cloth(kind.Canvas, kind.Worn));
        foreach (float side in new[] { -0.3f, 0.3f }) Tube(thick * 1.05f, 0.06f, side * wide, Cloth(new(0.4f, 0.24f, 0.16f), 0.5f));
        Tube(0.04f, wide * 1.25f, 0f, GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres"));
        return roll;
    }
}
