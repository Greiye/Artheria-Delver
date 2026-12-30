using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The temple guardian: the soldier's body ten metres tall and in stone, to be climbed as in Dragon's Dogma while it walks about.
//   holds     all over it, each fixed to the bone under it. The motor's limb climbing carries whoever is on them (ParkourMotor.LimbClimb)
//   cores     calf, back and nape, one lit at a time. Climb to it, hold interact. It drops to one knee when one breaks, and bows down with the last
//   shaking   while someone is on it: it warns, then shakes. Keep still and it costs half as much grip as climbing on through it
//   slam      both fists on whoever stands in front of it
// Its body is on a layer of its own that the motor's climbing and vaulting never look at. Whoever is climbing it is let through its
// colliders, as the holds already keep them outside it.
public partial class Giant : Node3D
{
    public enum Doing { Asleep, Walking, Slamming, Warning, Shaking, Kneeling, Done }

    public const float Tall = 10f;
    public const uint Layer = 1u << 9;
    public const float DrainTime = 2.5f, CoreReach = 1.25f;
    public const float Pace = 1.1f, TurnRate = 0.55f;               // metres and radians a second
    public const float WalkFor = 6f, WarnFor = 1f, ShakeFor = 2.4f, KneelFor = 7f, SlamFor = 2.6f, SlamEvery = 5f;
    public const float ShakeStrain = 1.1f;                          // on top of what the climb costs, twice that while a limb moves
    public const float SlamReach = 3.2f, SlamHurts = 40f;

    public DemoPlayer Player { get; init; }
    public Vector3[] Path { get; init; } = [];                      // where it wanders with nobody on the ground to go after, in its parent's space
    public Rect2 Bounds { get; init; }                              // x and z it stays within
    public Doing Now { get; private set; } = Doing.Asleep;
    public int Broken { get; private set; }
    public float Drained { get; private set; }                      // 0..1 of the lit core
    public bool Climbed { get; private set; }
    public Vector3 CoreAt => _cores[Mathf.Min(Broken, _cores.Count - 1)].Node.GlobalPosition;
    public string CoreName => _cores[Mathf.Min(Broken, _cores.Count - 1)].Name;
    public IReadOnlyList<Node3D> Holds => _holds;

    public event Action<int> Broke;                                 // how many are gone now
    public event Action<Vector3> Slammed;
    public event Action<Doing> Changed;

    private sealed record Core(string Name, Node3D Node, MeshInstance3D Ball, OmniLight3D Light);
    private sealed record Solid(CollisionObject3D Body, float Radius, float Half);

    private Skeleton3D _skeleton;
    private AnimationPlayer _anim;
    private readonly Dictionary<int, AnimatableBody3D> _bones = new();
    private readonly List<Node3D> _holds = new();
    private readonly List<Core> _cores = new();
    private readonly List<Solid> _solids = new();
    private float _scale, _time, _walkPace = 1f, _sinceSlam;
    private int _step;
    private bool _struck, _through;

    public override void _Ready()
    {
        ProcessPhysicsPriority = -20;       // before whoever climbs it
        var model = GD.Load<PackedScene>("res://demo/models/soldier.glb").Instantiate<Node3D>();
        AddChild(model);
        _scale = Tall / 2.79f;
        model.Scale = Vector3.One * _scale;
        _skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        _anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        PoseClips.AddGiant(_anim, _skeleton);
        _anim.GetAnimation("walk").LoopMode = Animation.LoopModeEnum.Linear;
        _walkPace = PoseClips.GaitSpeed(_anim, _skeleton, "walk") * _scale;
        _skeleton.ResetBonePoses();

        var stone = CaveKit.Shaded("giant");
        stone.SetShaderParameter("albedo_tex", CaveKit.Tex("masonry_diff.jpg"));
        stone.SetShaderParameter("moss_tex", CaveKit.Tex("moss_diff.jpg"));
        stone.SetShaderParameter("scale", 0.3f);
        stone.SetShaderParameter("tint", new Color(0.86f, 0.9f, 0.86f));
        var skin = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().SelectMany(mesh => Petrify(mesh, stone)).ToList();
        MakeSolids();
        MakeHolds(skin);
        MakeCore("calf", "RightLeg", 0.5f, skin);
        MakeCore("back", "Spine2", 0.35f, skin);
        MakeCore("nape", "Neck", 0.75f, skin);
        Play("giant_idle", 0.35f, 0f);
        Advance(0f);
        ShowCores();
    }

    // ---------- the body ----------
    private readonly record struct Skin(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, int Bone);

    // At rest, in the giant's own space
    private Vector3 At(Transform3D rest, Vector3 local) => rest * local * _scale;
    private Transform3D Rest(int bone) => new(Basis.Identity, Vector3.Zero) { Origin = _skeleton.GetBoneGlobalRest(bone).Origin * _scale, Basis = _skeleton.GetBoneGlobalRest(bone).Basis.Orthonormalized() };

    // Gives a mesh its stone, and says where its surface is at rest and which bone each bit goes with
    private List<Skin> Petrify(MeshInstance3D part, Material stone)
    {
        var old = part.Mesh.SurfaceGetArrays(0);
        var v = old[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var n = old[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var bones = old[(int)Mesh.ArrayType.Bones].AsInt32Array();
        var weights = old[(int)Mesh.ArrayType.Weights].AsFloat32Array();
        var index = old[(int)Mesh.ArrayType.Index].AsInt32Array();
        var binds = Enumerable.Range(0, part.Skin.GetBindCount()).Select(i =>
        {
            int bone = part.Skin.GetBindBone(i);
            if (bone < 0) bone = _skeleton.FindBone(part.Skin.GetBindName(i));
            return (Bone: bone, Place: _skeleton.GetBoneGlobalRest(bone) * part.Skin.GetBindPose(i));
        }).ToArray();
        int each = bones.Length / v.Length;
        var at = new Vector3[v.Length];
        var facing = new Vector3[v.Length];
        var with = new int[v.Length];
        float[] rest = new float[v.Length * 3], restN = new float[v.Length * 3];
        for (int i = 0; i < v.Length; i++)
        {
            float most = -1f;
            for (int k = 0; k < each; k++)
            {
                float w = weights[i * each + k];
                if (w <= 0f) continue;
                var bind = binds[bones[i * each + k]];
                at[i] += bind.Place * v[i] * w;
                facing[i] += bind.Place.Basis * n[i] * w;
                if (w > most) (most, with[i]) = (w, bind.Bone);
            }
            at[i] *= _scale;
            facing[i] = facing[i].Normalized();
            for (int k = 0; k < 3; k++) (rest[i * 3 + k], restN[i * 3 + k]) = (at[i][k], facing[i][k]);
        }
        old[(int)Mesh.ArrayType.Custom0] = rest;
        old[(int)Mesh.ArrayType.Custom1] = restN;
        var mesh = new ArrayMesh();
        const int rgb = (int)Mesh.ArrayCustomFormat.RgbFloat;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, old, flags: (Mesh.ArrayFormat)((rgb << (int)Mesh.ArrayFormat.FormatCustom0Shift) | (rgb << (int)Mesh.ArrayFormat.FormatCustom1Shift)));
        part.Mesh = mesh;
        part.MaterialOverride = stone;
        part.ExtraCullMargin = Tall;

        var skin = new List<Skin>();
        for (int i = 0; i + 2 < index.Length; i += 3)
        {
            var (a, b, c) = (index[i], index[i + 1], index[i + 2]);
            Vector3 out_ = (facing[a] + facing[b] + facing[c]).Normalized();
            skin.Add(new(at[a], at[b], at[c], out_, with[a] == with[c] ? with[a] : with[b]));
        }
        return skin;
    }

    private int Bone(string name) => Enumerable.Range(0, _skeleton.GetBoneCount()).First(i => _skeleton.GetBoneName(i).EndsWith(name));

    // A body that goes where a bone goes, for its solid part and the holds on it
    private AnimatableBody3D With(int bone)
    {
        if (_bones.TryGetValue(bone, out var body)) return body;
        AddChild(body = new AnimatableBody3D { Name = $"Bone{bone}", SyncToPhysics = false, CollisionLayer = Layer, CollisionMask = 0, Transform = Rest(bone) });
        return _bones[bone] = body;
    }

    private void MakeSolids()
    {
        foreach (var (from, to, radius) in new[] { ("Hips", "Spine1", 0.62f), ("Spine1", "Neck", 0.72f), ("Head", "HeadTop_End", 0.5f),
            ("LeftUpLeg", "LeftLeg", 0.4f), ("LeftLeg", "LeftFoot", 0.3f), ("LeftFoot", "LeftToe_End", 0.26f), ("RightUpLeg", "RightLeg", 0.4f), ("RightLeg", "RightFoot", 0.3f), ("RightFoot", "RightToe_End", 0.26f),
            ("LeftArm", "LeftForeArm", 0.28f), ("LeftForeArm", "LeftHand", 0.24f), ("RightArm", "RightForeArm", 0.28f), ("RightForeArm", "RightHand", 0.24f) })
        {
            int bone = Bone(from);
            var body = With(bone);
            Vector3 end = Rest(bone).AffineInverse() * Rest(Bone(to)).Origin;
            float half = end.Length() * 0.5f;
            Vector3 up = end.Normalized(), side = (Mathf.Abs(up.X) < 0.9f ? Vector3.Right : Vector3.Back).Cross(up).Normalized();
            body.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = radius, Height = half * 2f + radius }, Transform = new Transform3D(new Basis(side, up, side.Cross(up)), end * 0.5f) });
            _solids.Add(new(body, radius, half));
        }
    }

    // Laid over the whole surface at arm's length from one another, wherever it is steep enough to climb. Always the same ones
    private void MakeHolds(List<Skin> skin)
    {
        const float apart = 0.3f;
        var spots = new List<(Vector3 At, Vector3 Out, int Bone)>();
        foreach (var s in skin)
        {
            if (Mathf.Abs(s.Normal.Y) > 0.85f || s.A.Y < 0.35f) continue;
            int cuts = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(s.A.DistanceTo(s.B), Mathf.Max(s.B.DistanceTo(s.C), s.C.DistanceTo(s.A))) / 0.12f));
            for (int i = 0; i <= cuts; i++) for (int j = 0; j <= cuts - i; j++)
            {
                float u = (float)i / cuts, w = (float)j / cuts;
                spots.Add((s.A + (s.B - s.A) * u + (s.C - s.A) * w, s.Normal, s.Bone));
            }
        }
        var taken = new Dictionary<Vector3I, List<Vector3>>();
        Vector3I Cell(Vector3 at) => (Vector3I)(at / apart).Floor();
        var chips = new Dictionary<int, List<Transform3D>>();
        foreach (var (at, out_, bone) in spots.OrderBy(s => Mathf.Round(s.At.Y / 0.3f)).ThenBy(s => Mathf.Atan2(s.At.X, s.At.Z)))
        {
            if (Bald(bone)) continue;
            var cell = Cell(at);
            bool close = false;
            for (int x = -1; x <= 1 && !close; x++) for (int y = -1; y <= 1 && !close; y++) for (int z = -1; z <= 1 && !close; z++)
                close = taken.TryGetValue(cell + new Vector3I(x, y, z), out var there) && there.Exists(p => p.DistanceTo(at) < apart);
            if (close) continue;
            if (!taken.TryGetValue(cell, out var list)) taken[cell] = list = new();
            list.Add(at);
            // Good behind, where the cores are, and poorer in front
            float quality = out_.Z < -0.2f ? 0.92f : out_.Z < 0.4f ? 0.8f : 0.6f;
            var place = Rest(bone).AffineInverse() * new Transform3D(Facing(out_), at + out_ * 0.03f);
            var hold = new Marker3D { Transform = place };
            hold.SetMeta("quality", quality);
            hold.SetMeta("faces", true);
            hold.AddToGroup("climb_hold");
            With(bone).AddChild(hold);
            _holds.Add(hold);
            if (!chips.TryGetValue(bone, out var on)) chips[bone] = on = new();
            float wide = Mathf.Lerp(0.12f, 0.24f, Mathf.InverseLerp(0.6f, 0.92f, quality));
            on.Add(place * new Transform3D(new Basis(Vector3.Back, (_holds.Count * 5 % 9 - 4) * 0.07f) * Basis.FromScale(new Vector3(wide, 0.09f, 0.13f)), Vector3.Zero));
        }
        var paint = new StandardMaterial3D { AlbedoColor = new Color(0.72f, 0.68f, 0.52f), Roughness = 0.95f };
        foreach (var (bone, places) in chips)
        {
            var boxes = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = Vector3.One, Material = paint }, InstanceCount = places.Count };
            for (int i = 0; i < places.Count; i++) boxes.SetInstanceTransform(i, places[i]);
            With(bone).AddChild(new MultiMeshInstance3D { Multimesh = boxes });
        }
    }

    // Nothing on hands and feet: a slam or a step would crush whoever hung there
    private bool Bald(int bone) => _skeleton.GetBoneName(bone).ToString() is var name && (name.Contains("Hand") || name.Contains("Foot") || name.Contains("Toe"));

    private static Basis Facing(Vector3 out_)
    {
        Vector3 right = Vector3.Up.Cross(out_).Normalized();
        return new Basis(right, out_.Cross(right), out_);
    }

    // Set into the surface behind a bone, part of the way along it
    private void MakeCore(string name, string bone, float along, List<Skin> skin)
    {
        int b = Bone(bone);
        int next = Enumerable.Range(0, _skeleton.GetBoneCount()).First(i => _skeleton.GetBoneParent(i) == b);
        Vector3 middle = Rest(b).Origin.Lerp(Rest(next).Origin, along);
        float back = skin.Select(s => (Mid: (s.A + s.B + s.C) / 3f, s.Normal)).Where(s => s.Normal.Z < -0.3f && Mathf.Abs(s.Mid.X - middle.X) < 0.35f && Mathf.Abs(s.Mid.Y - middle.Y) < 0.4f).Select(s => s.Mid.Z).DefaultIfEmpty(middle.Z - 0.5f).Min();
        var node = new Node3D { Name = "Core_" + name, Transform = Rest(b).AffineInverse() * new Transform3D(Basis.Identity, middle with { Z = back }) };
        With(b).AddChild(node);
        var ball = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f } };
        node.AddChild(ball);
        node.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.36f, Material = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.31f, 0.3f), Roughness = 0.8f } }, Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f) });
        var light = new OmniLight3D { Position = new Vector3(0f, 0f, -0.5f), LightColor = new Color(0.2f, 0.95f, 0.9f), OmniRange = 5f, ShadowEnabled = false };
        node.AddChild(light);
        _cores.Add(new(name, node, ball, light));
    }

    private void ShowCores()
    {
        for (int i = 0; i < _cores.Count; i++)
        {
            bool lit = i == Broken && Now != Doing.Done;
            Color glow = lit ? new Color(0.2f, 0.95f, 0.9f) : new Color(0.75f, 0.45f, 0.15f);
            _cores[i].Ball.MaterialOverride = i < Broken ? new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 1f }
                : new StandardMaterial3D { AlbedoColor = glow, EmissionEnabled = true, Emission = glow, EmissionEnergyMultiplier = lit ? 2.4f : 0.35f };
            _cores[i].Light.Visible = lit;
        }
    }

    // ---------- what it does ----------
    public void Wake() { if (Now == Doing.Asleep) Turn(Doing.Walking); }

    // Down already, for whoever starts after it
    public void Lie() { Broken = _cores.Count; Turn(Doing.Done); _anim.Advance(5f); Advance(0f); }

    // Is the player where they can get at the lit core
    public bool AtCore => Now != Doing.Asleep && Now != Doing.Done && Climbed && (Player.GlobalPosition + Vector3.Up * 1.2f).DistanceTo(CoreAt) < CoreReach;

    public void Drain(float dt)
    {
        if (Now is Doing.Asleep or Doing.Done) return;
        Drained += dt / DrainTime;
        if (Drained >= 1f) Break();
    }

    public void Break()
    {
        if (Now is Doing.Asleep or Doing.Done) return;
        CombatFx.Burst(GetParent(), CoreAt, new Color(0.3f, 1f, 0.95f), 40, 5f, 0.14f);
        Drained = 0f;
        Broken++;
        Turn(Broken >= _cores.Count ? Doing.Done : Doing.Kneeling);
        Broke?.Invoke(Broken);
    }

    private void Turn(Doing what)
    {
        (Now, _time, _struck) = (what, 0f, false);
        switch (what)
        {
            case Doing.Walking: Play("walk", Pace / _walkPace, 0.8f); break;
            case Doing.Slamming: Play("giant_slam", 1f / SlamFor, 0.35f); break;
            case Doing.Warning: Play("giant_idle", 0.8f, 0.5f); break;
            case Doing.Shaking: Play("giant_shake", 1f / ShakeFor, 0.25f); break;
            case Doing.Kneeling: Play("giant_kneel", 0.3f, 1.1f); break;
            case Doing.Done: Play("giant_bow", 1f, 2.2f); break;
        }
        ShowCores();
        Changed?.Invoke(what);
    }

    private void Play(string clip, float speed, float blend) => _anim.Play(clip, blend, speed);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        _sinceSlam += dt;
        Vector3 me = GlobalPosition, them = Player.GlobalPosition;
        Climbed = Player.Motor.IsOnMovingHolds;
        bool ground = !Climbed && them.Y < me.Y + 2.2f && Player.Classes.Self.IsAlive;
        switch (Now)
        {
            case Doing.Walking:
                if (Climbed && _time > WalkFor) { Turn(Doing.Warning); break; }
                Vector3 to = ground ? them : Path.Length > 0 ? GetParent<Node3D>().ToGlobal(Path[_step]) : me;
                Vector3 way = (to - me) with { Y = 0f };
                if (!ground && way.Length() < 0.8f && Path.Length > 0) _step = (_step + 1) % Path.Length;
                float off = way.LengthSquared() > 0.01f ? GlobalBasis.Z.SignedAngleTo(way.Normalized(), Vector3.Up) : 0f;
                RotateY(Mathf.Clamp(off, -TurnRate * dt, TurnRate * dt));
                if (ground && way.Length() < 4.2f && Mathf.Abs(off) < 0.5f && _sinceSlam > SlamEvery) { Turn(Doing.Slamming); break; }
                float go = ground && way.Length() < 2.6f ? 0f : Mathf.Clamp(1.3f - Mathf.Abs(off), 0.15f, 1f);
                _anim.SpeedScale = Mathf.MoveToward(_anim.SpeedScale, Mathf.Max(go, Mathf.Abs(off) > 0.1f ? 0.5f : 0.02f), dt);
                Position = Within(Position + GetParent<Node3D>().GlobalBasis.Inverse() * GlobalBasis.Z * Pace * go * dt);
                break;
            case Doing.Slamming:
                if (!_struck && _time > SlamFor * 0.58f) { _struck = true; Slam(); }
                if (_time > SlamFor) { _sinceSlam = 0f; Turn(Doing.Walking); }
                break;
            case Doing.Warning when _time > WarnFor: Turn(Climbed ? Doing.Shaking : Doing.Walking); break;
            case Doing.Shaking when _time > ShakeFor: Turn(Doing.Walking); break;
            case Doing.Kneeling when _time > KneelFor: Turn(Doing.Walking); break;
        }
        if (Now != Doing.Walking) _anim.SpeedScale = 1f;
        Player.Motor.HoldShake = Climbed && Now == Doing.Shaking ? ShakeStrain : 0f;
        Player.Motor.LimbButtons = !AtCore;
        Advance(dt);
        LetThrough();
        if (Broken < _cores.Count) _cores[Broken].Light.LightEnergy = 1.6f + 0.8f * Mathf.Sin(_time * 4f);
    }

    private Vector3 Within(Vector3 at) => Bounds.Size == Vector2.Zero ? at : at with { X = Mathf.Clamp(at.X, Bounds.Position.X, Bounds.End.X), Z = Mathf.Clamp(at.Z, Bounds.Position.Y, Bounds.End.Y) };

    private void Slam()
    {
        Vector3 at = GlobalPosition + GlobalBasis.Z * 2.6f;
        CombatFx.Ring(GetParent(), at + Vector3.Up * 0.1f, SlamReach, new Color(0.8f, 0.75f, 0.6f), 0.6f);
        CombatFx.Burst(GetParent(), at, new Color(0.55f, 0.52f, 0.45f), 40, 5f, 0.2f);
        Slammed?.Invoke(at);
    }

    // Moves the figure, then everything fixed to its bones
    private void Advance(float dt)
    {
        _anim.Advance(dt);
        // Its feet carry it: whatever the clip does with the hips, the lower one stays on the ground
        Transform3D here = GlobalTransform;
        foreach (var (bone, body) in _bones)
        {
            var pose = _skeleton.GetBoneGlobalPose(bone);
            body.GlobalTransform = here * new Transform3D(pose.Basis.Orthonormalized(), pose.Origin * _scale);
        }
    }

    // Climbers pass through its body, until they are clear of it again
    private void LetThrough()
    {
        bool through = Climbed || Player.Motor.IsLimbClimbing || _through && Touching();
        if (through == _through) return;
        _through = through;
        foreach (var solid in _bones.Values) if (through) Player.AddCollisionExceptionWith(solid); else Player.RemoveCollisionExceptionWith(solid);
    }

    private bool Touching() => Clearance(Player.GlobalPosition + Vector3.Up * 0.35f, Player.GlobalPosition + Vector3.Up * 1.45f) < 0.4f;

    // How far an upright line is outside the solid parts, less than nothing when inside one
    public float Clearance(Vector3 low, Vector3 high)
    {
        float least = float.MaxValue;
        foreach (var solid in _solids)
        {
            var shape = solid.Body.GetChildren().OfType<CollisionShape3D>().First().GlobalTransform;
            Vector3 up = shape.Basis.Y * solid.Half;
            var near = Geometry3D.GetClosestPointsBetweenSegments(shape.Origin - up, shape.Origin + up, low, high);
            least = Mathf.Min(least, near[0].DistanceTo(near[1]) - solid.Radius);
        }
        return least;
    }

    public override void _ExitTree()
    {
        if (!IsInstanceValid(Player)) return;
        Player.Motor.HoldShake = 0f;
        Player.Motor.LimbButtons = true;
    }
}
