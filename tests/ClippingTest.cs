using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// How deep the drawn body goes into walls and furniture, limp and on its feet
// Run: godot --headless --fixed-fps 60 --path . res://tests/clipping_test.tscn
public partial class ClippingTest : Node
{
    private static readonly Vector3 Open = new(20f, 60.05f, 20f);      // a floor of its own, high above the map, clear of whatever is put in the hall
    // With the thickness of the flesh about the bone
    private static readonly (string From, string To, float Thick)[] Limbs =
    [
        ("LeftArm", "LeftForeArm", 0.045f), ("LeftForeArm", "LeftHand", 0.035f), ("RightArm", "RightForeArm", 0.045f), ("RightForeArm", "RightHand", 0.035f),
        ("LeftUpLeg", "LeftLeg", 0.06f), ("LeftLeg", "LeftFoot", 0.045f), ("LeftFoot", "LeftToeBase", 0.03f),
        ("RightUpLeg", "RightLeg", 0.06f), ("RightLeg", "RightFoot", 0.045f), ("RightFoot", "RightToeBase", 0.03f),
        ("Hips", "Spine1", 0.09f), ("Spine1", "Neck", 0.08f), ("Neck", "Head", 0.06f), ("Head", "HeadTop_End", 0.07f),
    ];

    private int _failures, _frames, _inside;
    private float _deepest, _total;
    private string _where;
    private DemoPlayer _player;
    private Skeleton3D _skeleton;
    private Node3D _set;
    private readonly Dictionary<string, int> _bones = [];
    private static readonly BoxShape3D Ball = new();      // not a sphere: with its middle inside a box, a sphere is told the wrong way out
    private readonly PhysicsShapeQueryParameters3D _touch = new() { Shape = Ball, CollisionMask = 3 };

    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        GD.Seed(7);
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        var floor = new StaticBody3D { Position = Open + Vector3.Down * 0.55f };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(60f, 1f, 60f) } });
        AddChild(floor);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.Enemies = false;
        Motor.ClumsyMovement = Motor.FallDamage = false;
        _skeleton = _player.Weapons.Skeleton;
        _touch.Exclude = [_player.GetRid()];
        _skeleton.SkeletonUpdated += Look;
        try
        {
            await Limp(PropKind.Chair);
            await Limp(PropKind.Box);
            await Limp(PropKind.Crate);
            await Limp(PropKind.Table);
            _floorless = true;
            await Beside("walk", 0.02f);
            await Beside(null, 0.02f);
            await Beside("sprint", 0.05f);
            await Against();
            await Facing("stand", 0.02f);
            await Facing("crouch", 0.02f);
            await Facing("prone", 0.02f);
            _player.Classes.Use(new BoxerKit());
            await Facing("boxing", 0.1f);
            _player.Classes.Use(new FighterKit());
            await Facing("fighting", 0.1f);
            _player.Classes.Use(null);
            await Over("Walking into a chair", PropKind.Chair, "walk", null);
            await Over("Running into a chair", PropKind.Chair, "run", null);
            await Over("Running into a box", PropKind.Box, "run", null);
            await Over("Vaulting a table", PropKind.Table, "run", "jump");
            await Over("Vaulting a crate", PropKind.Crate, "run", "jump");
            await Over("Sliding into a crate", PropKind.Crate, "run", "slide");
            await Over("Rolling into a crate", PropKind.Crate, "run", "roll");
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Thrown at a piece of furniture from each side
    private async Task Limp(PropKind kind)
    {
        Begin();
        for (int i = 0; i < 6; i++)
        {
            Stage();
            Prop.Spawn(_set, kind, Open + Vector3.Up * 0.02f);
            Vector3 way = Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Tau / 6f);
            Put(Open - way * 1.6f + Vector3.Up * 0.6f, Mathf.Atan2(-way.X, -way.Z) + i % 2 * Mathf.Pi);
            await Frames(3);
            Motor.StayDown = true;
            Motor.StartRagdoll(new Vector3(way.Z, 0f, -way.X) * 3f);
            foreach (var body in GetTree().Root.FindChildren("*", "RigidBody3D", true, false).OfType<RigidBody3D>().Where(b => b.GetParent().Name.ToString().StartsWith("Ragdoll"))) body.LinearVelocity = way * 4f + Vector3.Up;
            await Frames(20);
            _measuring = true;
            await Frames(130);
            _measuring = false;
        }
        Motor.StayDown = false;
        // No two falls are alike, and a knock can wedge something in for a moment: a few centimetres nearly always, never far
        float usual = _depths.Order().ElementAt((int)(_depths.Count * 0.98f));
        Check($"Limp over a {kind.Name} stays out of it", usual <= 0.05f && _deepest <= 0.16f, $"{usual * 100f:0} cm at most in 98% of the frames, of 5, and once {_deepest * 100f:0} ({_where}), of 16");
    }

    // Along a wall, as close as the body goes
    private async Task Beside(string pace, float gap)
    {
        Begin();
        foreach (float side in new[] { -1f, 1f })
        {
            Stage();
            Wall(Open + new Vector3(side * (0.35f + gap + 1f), 1.5f, 0f), new Vector3(2f, 3f, 30f));
            Put(Open + Vector3.Back * 8f, 0f);
            await Frames(10);
            if (pace != null) Input.ActionPress("forward");
            if (pace == "sprint") Input.ActionPress("sprint");
            await Frames(30);
            _measuring = true;
            await Frames(pace == "sprint" ? 70 : 120);
            _measuring = false;
            Input.ActionRelease("forward");
            Input.ActionRelease("sprint");
        }
        End(pace == null ? "Standing by a wall" : $"{pace} along a wall", 0.05f);
    }

    // Walks up to a table and a crate, and stands there
    private async Task Against()
    {
        Begin();
        foreach (var kind in new[] { PropKind.Table, PropKind.Crate, PropKind.Cabinet })
        {
            Stage();
            Prop.Spawn(_set, kind, Open).Freeze = true;
            Put(Open + Vector3.Back * 2.5f, 0f);
            await Frames(10);
            _measuring = true;
            Input.ActionPress("forward", 0.5f);
            await Frames(120);
            Input.ActionRelease("forward");
            await Frames(60);
            _measuring = false;
        }
        End("Walking up to furniture", 0.05f);
    }

    // Straight at a wall: turning round on the spot, crouched, lying down, and hitting it
    private async Task Facing(string how, float gap)
    {
        Begin();
        for (int i = 0; i < 4; i++)
        {
            Stage();
            Wall(Open + Vector3.Forward * (0.35f + gap + 1f), new Vector3(6f, 3f, 2f));
            Put(Open + (how is "boxing" or "fighting" ? Vector3.Back * 0.3f : Vector3.Zero), how is "boxing" or "fighting" ? i * 0.3f - 0.45f : i * Mathf.Pi * 0.5f);
            await Frames(10);
            if (how is "crouch" or "prone") await Tap("slide", how == "prone" ? 45 : 3);
            await Frames(50);
            _measuring = true;
            if (how is "boxing" or "fighting") foreach (string blow in new[] { "attack", "attack", "dash", "aim", "flip" }) { await Tap(blow, 3); await Frames(35); }
            await Frames(60);
            _measuring = false;
            if (i == 0) GD.Print($"  {how}: crouching {Motor.IsCrouching}, crawling {Motor.IsCrawling}");
            Motor.CancelAll();
            if (Motor.IsCrouching || Motor.IsCrawling) { await Tap("jump", 3); await Frames(60); }
        }
        End($"{how} at a wall", 0.05f);
    }

    private async Task Over(string what, PropKind kind, string pace, string press)
    {
        Begin();
        for (int i = 0; i < 4; i++)
        {
            Stage();
            Prop.Spawn(_set, kind, Open, i * Mathf.Pi * 0.5f);
            Put(Open + Vector3.Back * 4f, 0f);
            await Frames(10);
            _measuring = true;
            Input.ActionPress("forward", pace == "walk" ? 0.5f : 1f);
            for (int k = 0; k < 120 && _player.GlobalPosition.Z - Open.Z > 1.3f; k++) await Frames(1);
            if (press != null) await Tap(press, 4);
            await Frames(80);
            Input.ActionRelease("forward");
            _measuring = false;
        }
        End(what, 0.05f);
    }

    private async Task Tap(string action, int frames)
    {
        Input.ActionPress(action);
        await Frames(frames);
        Input.ActionRelease(action);
        await Frames(2);
    }

    private readonly List<float> _depths = [];
    private bool _measuring, _floorless;

    private void Begin()
    {
        (_frames, _inside, _deepest, _total, _where) = (0, 0, 0f, 0f, "");
        _depths.Clear();
    }

    private void End(string what, float most)
        => Check($"{what} stays out of it", _frames > 0 && _deepest <= most, $"{_deepest * 100f:0} cm at most ({_where}), of {most * 100f:0}. Inside in {100f * _inside / Mathf.Max(_frames, 1):0}% of the frames, {100f * _total / Mathf.Max(_inside, 1):0.0} cm on average");

    private void Stage()
    {
        if (_set != null) { RemoveChild(_set); _set.QueueFree(); }
        AddChild(_set = new Node3D());
    }

    private void Wall(Vector3 at, Vector3 size)
    {
        var wall = new StaticBody3D { Position = at };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _set.AddChild(wall);
    }

    private void Put(Vector3 at, float yaw)
    {
        Motor.CancelAll();
        (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (at, new Vector3(0f, yaw, 0f), Vector3.Zero);
        _player.Camera.Rotation = Vector3.Zero;
    }

    private void Look()
    {
        if (!_measuring) return;
        _frames++;
        float worst = 0f;
        foreach (var (from, to, thick) in Limbs)
        {
            Vector3 a = At(from), b = At(to);
            foreach (float t in new[] { 0.5f, 1f })
                if (Depth(a.Lerp(b, t), thick) is var deep && deep > worst)
                {
                    worst = deep;
                    if (deep > _deepest) (_deepest, _where) = (deep, t == 1f ? to : $"{from}-{to}");
                }
        }
        _depths.Add(worst);
        if (worst <= 0.01f) return;
        _inside++;
        _total += worst;
    }

    private float Depth(Vector3 at, float thick)
    {
        Ball.Size = Vector3.One * thick * 1.8f;
        _touch.Transform = new Transform3D(Basis.Identity, at);
        var pairs = _player.GetWorld3D().DirectSpaceState.CollideShape(_touch, 8);
        float most = 0f;
        for (int i = 0; i + 1 < pairs.Count; i += 2)
        {
            Vector3 push = pairs[i + 1] - pairs[i];
            if (_floorless && Mathf.Abs(push.Y) > push.Length() * 0.7f) continue;      // stands on it
            most = Mathf.Max(most, push.Length());
        }
        return most;
    }

    private Vector3 At(string ending)
    {
        if (!_bones.TryGetValue(ending, out int bone))
        {
            for (bone = 0; bone < _skeleton.GetBoneCount(); bone++) if (_skeleton.GetBoneName(bone).EndsWith(ending)) break;
            _bones[ending] = bone;
        }
        return _skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(bone).Origin;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string name, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : $"  ({detail})")}");
    }
}
