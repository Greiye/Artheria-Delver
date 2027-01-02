using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

// The player sets a tent up, packs it or lays its bed, with their own hands, while the camera goes round them. Every step is an Act: where
// one stands, what the hands are on and how far the part of the tent is, all from 0 to 1, so packing is the same steps backward. A button
// skips to the end, which is the same either way.
public partial class CampWork : Node3D
{
    public enum Job { Pitch, Pack, Bed }

    public DemoPlayer Player { get; init; }
    public TentModel Tent { get; init; }
    public TentDecor Decor { get; init; }
    public CampYard Yard { get; init; }
    public Job Doing { get; init; }
    public Action Then { get; init; }
    public Func<bool> Hurry { get; init; }          // a fight came near: no more time for this

    public Node3D Wagon { get; init; }              // big enough to hide everything, so the camera keeps clear of it

    public string Step { get; private set; } = "";  // what is being done, or "walk"
    public bool Over { get; private set; }
    public IReadOnlyList<string> Steps => [.. _acts.Select(a => a.Name)];

    public float Done => _done;                     // of this step, 0 to 1
    public bool Reached => _weight >= 1f;           // the hands are where they should be
    public float HandsOff => Mathf.Max(_hands.LeftShort.Length(), _hands.RightShort.Length());      // how far too short the arms are, m

    private const float Walk = 1.5f, Deaf = 0.3f, Sunk = 0.05f;    // m/s; seconds in which the press that began it can't skip it; m the body may be off its feet

    private sealed record Act(string Name, float Seconds, Vector3 From, Vector3 To, Action<float> Set)
    {
        public Vector3[] Via { get; init; } = [];                       // on the way here from the step before
        public Func<float, Vector3> Look { get; init; }
        public Func<float, (Vector3 Left, Vector3 Right)> Hands { get; init; }
        public Func<float, (string Clip, float Bow)> Pose { get; init; }  // Bow: how far the back bends, degrees
        public int Blows { get; init; }                                 // of the mallet
        public string Sound { get; init; }
    }

    private readonly List<Act> _acts = new();
    private readonly Queue<Vector3> _way = new();
    private bool Back => Doing == Job.Pack;
    private int _at = -1, _blow;
    private float _done, _gone, _yaw, _weight, _bow, _angle, _far, _check, _look, _side = 0.95f, _high = 0.42f;
    private Vector3 _end;
    private string _clip = "";
    private Stillness _still;
    private AnimationPlayer _body;
    private HandIK _hands;
    private BackBend _bend;
    private Camera3D _camera;
    private Node3D _mallet;
    private CanvasLayer _words;
    private uint _solid;

    private TentKind Kind => Tent.Kind;
    private float Deep => Kind.Out.Y;

    public override void _Ready()
    {
        _still = Stillness.Of(Player);
        Player.HitSounds.ProcessMode = ProcessModeEnum.Always;
        _body = (AnimationPlayer)Player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        var skeleton = (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        skeleton.AddChild(_bend = new BackBend { Name = "CampBack" });
        skeleton.AddChild(_hands = new HandIK { Name = "CampHands" });
        (_solid, Tent.Body.CollisionLayer) = (Tent.Body.CollisionLayer, 0);
        Mallet();
        Plan();
        if (Doing == Job.Pitch) foreach (var act in Enumerable.Reverse(_acts)) act.Set(0f);
        if (Doing == Job.Bed) _acts[0].Set(0f);
        _yaw = Player.Rotation.Y;
        AddChild(_camera = new Camera3D { TopLevel = true, Fov = 52f, Far = Player.Camera.Camera.Far, Environment = Player.Camera.Camera.Environment });
        Vector3 from = Tent.ToLocal(Player.GlobalPosition);
        Choose(from);
        _tall = _high;
        _angle = Mathf.Atan2(from.X, from.Z) + _side;
        _far = Reach;
        Film(0f);
        _camera.MakeCurrent();
        AddChild(_words = new CanvasLayer { Layer = 60 });
        var skip = new Label { Text = $"[{MoveList.ButtonFor(DemoPlayer.InteractAction, Input.GetConnectedJoypads().Count > 0)}] Skip", HorizontalAlignment = HorizontalAlignment.Right };
        skip.AddThemeFontSizeOverride("font_size", 20);
        skip.AddThemeConstantOverride("outline_size", 6);
        skip.AddThemeColorOverride("font_outline_color", Colors.Black);
        _words.AddChild(skip);
        skip.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight, Control.LayoutPresetMode.Minsize, 28);
        (skip.GrowHorizontal, skip.GrowVertical) = (Control.GrowDirection.Begin, Control.GrowDirection.Begin);
        Next();
    }

    // ---------- the steps ----------
    private void Plan()
    {
        float z = Deep;
        var bed = BedAct();
        if (Doing == Job.Bed) { _acts.Add(bed); _end = new(bed.To.X, 0f, Kind.BedAt.Z); return; }
        _end = new(0f, 0f, z + (Back ? 0.9f : 1.6f));

        Vector3 RollHand(float side) => new(side * 0.26f, Tent.RollSize * 1.7f + 0.05f, Tent.RollAt + 0.04f);
        _acts.Add(new("canvas", Deep * 2f / 0.62f, new(0f, 0f, z + 0.45f), new(0f, 0f, -z + 0.45f), t => Tent.Unrolled = t)
            { Look = t => new(0f, 0f, -z - 3f), Hands = _ => (RollHand(-1f), RollHand(1f)), Pose = _ => ("crouch_walk", 48f), Sound = "scuffle" });

        foreach (int i in Enumerable.Range(0, Tent.Poles).OrderBy(i => Tent.PoleFoot(i).Z))
        {
            Vector3 foot = Tent.PoleFoot(i);
            float way = TentModel.Lies(foot), side = foot.X > 0.1f ? -1f : 1f;
            Vector3 Grip(float t, float more)
            {
                float a = Mathf.DegToRad(88f) * (1f - t), g = Mathf.Lerp(0.85f, 1.15f, t) + more;
                return foot + new Vector3(0f, Mathf.Cos(a) * g + 0.04f, way * Mathf.Sin(a) * g);
            }
            _acts.Add(new("pole", 2.4f, foot + new Vector3(side * 0.32f, 0f, way * 0.95f), foot + new Vector3(side * 0.36f, 0f, way * 0.2f), t => Tent.SetPole(i, t))
                { Look = t => Grip(t, 0f), Hands = t => (Grip(t, way * side * 0.14f), Grip(t, -way * side * 0.14f)), Pose = t => t < (Back ? 0.58f : 0.4f) ? ("crouch_idle", 66f * (1f - t)) : ("idle", 62f * (1f - t)), Sound = "stick_wood" });
        }

        // The ridge is lifted by its end; the pavilion's roof goes up on a line, hand over hand
        float Pull(float t, int heaves) => (Mathf.Floor(t * heaves) + Mathf.SmoothStep(0f, 0.8f, t * heaves % 1f)) / heaves;
        float High(float t) => Mathf.Lerp(0.1f, Mathf.Min(Kind.Top, 1.95f), Pull(Mathf.Min(t, 0.9999f), 3));
        if (Kind.Pavilion)
            _acts.Add(new("raise", 6.4f, new(0f, 0f, z + 0.9f), new(0f, 0f, z + 1f), t => Tent.Raised = t >= 1f ? 1f : Pull(t, 8))
            {
                Look = _ => Vector3.Zero, Pose = _ => ("idle", 8f), Sound = "scuffle",
                Hands = t => { float a = t * 8f % 2f, l = 1.65f - 0.55f * Mathf.PingPong(a, 1f), r = 1.1f + 0.55f * Mathf.PingPong(a, 1f); return (new(-0.05f, l, z + 0.55f), new(0.05f, r, z + 0.55f)); },
            });
        else
            _acts.Add(new("raise", 4f, new(0f, 0f, z + 0.66f), new(0f, 0f, z + 0.58f), t => Tent.Raised = t >= 1f ? 1f : Pull(t, 3))
                { Look = _ => Vector3.Zero, Hands = t => (new(-0.12f, High(t), z + 0.22f), new(0.12f, High(t), z + 0.22f)), Pose = t => t < (Back ? 0.42f : 0.3f) ? ("crouch_idle", 66f * (1f - t)) : ("idle", 62f * (1f - t)), Sound = "scuffle" });

        for (int i = 0; i < Tent.Pegs; i++)
        {
            int peg = i;
            Vector3 at = Tent.PegAt(i), stand = at + new Vector3(Mathf.Sign(at.X) * 0.5f, 0f, 0.1f);
            const int blows = 4;
            float Driven(float t) => t <= 0f ? 0f : t >= 1f ? 1f : Mathf.Max(0.02f, Mathf.Floor(t * blows + 0.02f) / blows);
            Vector3 Top(float t) => at + Vector3.Up * (0.2f + 0.16f * (1f - (Back ? t : Driven(t))));
            _acts.Add(new("peg", 2.8f, stand, stand, t => Tent.SetPeg(peg, Back ? t : Driven(t)))
            {
                Via = i == 2 ? [stand with { X = -stand.X, Z = -z - 1f }, stand with { Z = -z - 1f }] : [],
                Look = _ => at, Blows = blows, Sound = "stick_wood", Pose = _ => ("crouch_idle", 42f),
                // Up slowly and down fast. Coming out, both hands pull
                Hands = t => Back ? (Top(t) + Vector3.Up * 0.03f, Top(t) + Vector3.Up * 0.09f)
                    : (Top(t) + Vector3.Up * 0.02f, Top(t) + Vector3.Up * (0.1f + 0.5f * Lifted(t * blows % 1f)) + Aside(at, stand) * 0.12f),
            });
        }
        if (Tent.HasBed) _acts.Add(bed);
        if (Decor.All.Count > 0) _acts.Add(Furniture(!Tent.HasBed));
        if (Yard.All.Count > 0) _acts.Add(Around());
    }

    private static float Lifted(float t) => t < 0.72f ? Mathf.SmoothStep(0f, 1f, t / 0.72f) : 1f - Mathf.Pow((t - 0.72f) / 0.28f, 2f);
    private static Vector3 Aside(Vector3 at, Vector3 stand) => ((stand - at) with { Y = 0f }).Normalized();

    private Act BedAct()
    {
        Vector3 bed = Kind.BedAt, head = bed + new Vector3(Kind.BedSize.X * 0.5f, 0f, -Kind.BedSize.Y * 0.5f);
        Vector3 near = new(head.X + 0.3f, 0f, head.Z + 0.25f), far = near with { Z = head.Z + Kind.BedSize.Y * 0.95f };
        float aside = Kind.Pavilion ? -0.5f : 0f, high = Kind.BedName == "bedroll" ? 0.14f : 0.4f;
        Vector3 Edge(float t, float more) => new(head.X - 0.1f, high, head.Z + Kind.BedSize.Y * Mathf.Max(t, 0.1f) + more);
        return new("bed", 3.4f, near, far, Tent.SetBed)
        {
            Via = [new(-Kind.Out.X - 0.6f, 0f, Deep + 1f), new(aside, 0f, Deep + 0.9f), new(aside, 0f, Deep - 0.4f)],
            Look = t => Edge(t, 0f) + Vector3.Left * 0.5f, Hands = t => (Edge(t, 0.15f), Edge(t, -0.15f)), Pose = _ => ("crouch_idle", 64f), Sound = "card_hand",
        };
    }

    // All that stands in it goes in from just behind the door, one after another
    private Act Furniture(bool first)
    {
        Vector3 at = new(Decor.ByTheDoor.X, 0f, Decor.ByTheDoor.Y);
        float aside = Kind.Pavilion ? -0.5f : 0f;
        Vector3[] way = first ? [new(-Kind.Out.X - 0.6f, 0f, Deep + 1f), new(aside, 0f, Deep + 0.9f)] : [new(aside, 0f, Deep - 0.5f)];
        int n = Decor.All.Count;
        // Each from the chest down to the floor
        Vector3 Hand(float t, float side) => at + new Vector3(side * 0.2f, Mathf.Lerp(1.05f, 0.78f, Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 0.999f) * n % 1f)), -0.36f);
        return new("things", 1.2f * Mathf.Clamp(n, 1, 8), at, at, Decor.Show) { Via = way, Look = _ => at + Vector3.Forward, Hands = t => (Hand(t, -1f), Hand(t, 1f)), Pose = _ => ("idle", 30f), Sound = "bench_put" };
    }

    // And what stands around it, from before the door. Last, and first to go
    private Act Around()
    {
        Vector3 at = new(0f, 0f, Deep + 1.3f);
        float aside = Kind.Pavilion ? -0.5f : 0f;
        int n = Yard.All.Count;
        Vector3[] way = Tent.HasBed || Decor.All.Count > 0 ? [new(aside, 0f, Deep - 0.4f), new(aside, 0f, Deep + 0.9f)] : [];
        Vector3 Hand(float t, float side) => at + new Vector3(side * 0.22f, Mathf.Lerp(1.05f, 0.78f, Mathf.SmoothStep(0f, 1f, Mathf.Min(t, 0.999f) * n % 1f)), 0.36f);
        return new("yard", 1.2f * Mathf.Clamp(n, 1, 8), at, at, Yard.Show) { Via = way, Look = _ => at + Vector3.Back, Hands = t => (Hand(t, 1f), Hand(t, -1f)), Pose = _ => ("idle", 30f), Sound = "bench_put" };
    }

    // ---------- going through them ----------
    private Act Now => _at >= 0 && _at < _acts.Count ? _acts[Back ? _acts.Count - 1 - _at : _at] : null;

    private void Next()
    {
        var was = Now;
        _at++;
        (_done, _blow) = (0f, 0);
        if (Now is { } act)
        {
            if (!Back) { if (Doing == Job.Pitch) foreach (var p in act.Via) _way.Enqueue(p); }
            else if (was != null) foreach (var p in was.Via.AsEnumerable().Reverse()) _way.Enqueue(p);
            else
            {
                _way.Enqueue(new(Kind.Pavilion ? -0.5f : 0f, 0f, Deep + 1.3f));
                if (act.Name is "bed" or "things") _way.Enqueue(new(Kind.Pavilion ? -0.5f : 0f, 0f, Deep - 0.4f));
                else _way.Enqueue(act.From with { Z = Deep + 1.3f });
            }
            _way.Enqueue(Back ? act.To : act.From);
            return;
        }
        if (was?.Name is "bed" or "things" && Doing == Job.Pitch) foreach (float z in new[] { Deep - 0.4f, Deep + 0.9f }) _way.Enqueue(new(Kind.Pavilion ? -0.5f : 0f, 0f, z));
        _way.Enqueue(_end);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Over) return;
        float dt = (float)delta;
        _gone += dt;
        if ((_check -= dt) < 0f) { _check = 0.5f; if (Hurry?.Invoke() == true) { Skip(); return; } }
        Player.Visual.Position = Player.Visual.Position.MoveToward(Player.Visual.Position.LimitLength(Sunk), 0.6f * dt);      // it may have begun with a foot on something
        if (_way.Count > 0) Go(dt);
        else if (Now is { } act) Labour(act, dt);
        else { Skip(); return; }
        Film(dt);
    }

    private void Go(float dt)
    {
        Step = "walk";
        Vector3 here = Tent.ToLocal(Player.GlobalPosition) with { Y = 0f }, to = _way.Peek(), way = to - here;
        float left = way.Length(), step = Walk * dt;
        if (left <= step) { Stand(to); _way.Dequeue(); if (_way.Count > 0) return; }
        else { Stand(here + way / left * step); if (left > 0.05f) Turn(way, 9f, dt); }
        Play(left > 0.1f ? "walk" : "idle", Player.Animator.Pace("walk", Walk));
        Hold(null, 0f, 0f, dt);
        _mallet.Visible = false;
    }

    private void Labour(Act act, float dt)
    {
        // Turned to it first
        float t = Back ? 1f - _done : _done;
        Vector3 at = act.From.Lerp(act.To, t), look = act.Look(t) - at;
        Step = act.Name;
        Turn(look, 7f, dt);
        bool ready = Mathf.Abs(Mathf.AngleDifference(Player.Rotation.Y, Facing(look))) < 0.25f && _weight > 0.9f;
        var (clip, bow) = act.Pose(t);
        float going = act.From.DistanceTo(act.To) / act.Seconds;
        if (clip == "crouch_walk" && !ready) clip = "crouch_idle";
        Play(clip, clip == "crouch_walk" ? Player.Animator.Pace(clip, going) * (Back ? -1f : 1f) : 1f);
        Hold(act, t, bow, dt);
        if (!ready) return;
        if (_done == 0f && act.Blows == 0 && act.Sound != null) Sound(act.Sound, at);
        _done = Mathf.Min(_done + dt / act.Seconds, 1f);
        t = Back ? 1f - _done : _done;
        act.Set(t);
        Stand(act.From.Lerp(act.To, t));
        if (act.Blows > 0 && !Back && (int)(_done * act.Blows + 0.02f) > _blow) { _blow++; Sound("hammer_wood", at); }
        if (_done < 1f) return;
        if (act.Name == "peg" && Back) Sound("stick_wood", at);
        Next();
    }

    private void Sound(string name, Vector3 at) => Player.HitSounds.Play(name, Tent.ToGlobal(at) + Vector3.Up * 0.3f, -4f);

    private void Play(string clip, float rate)
    {
        if (_clip != clip) { _body.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear; _body.Play(_clip = clip, 0.3f); }
        _body.SpeedScale = rate;
    }

    // The hands on what they work with, and the back bent down to it
    private void Hold(Act act, float t, float bow, float dt)
    {
        // Down first, then the hands take hold
        if (act == null || _weight > 0.3f || Mathf.Abs(_bow - bow) < 7f) _weight = Mathf.MoveToward(_weight, act != null ? 1f : 0f, dt * 2.2f);
        _bend.Degrees = _bow = Mathf.Lerp(_bow, bow, 1f - Mathf.Exp(-5f * dt));
        float w = Mathf.SmoothStep(0f, 1f, _weight);
        if (act != null)
        {
            var (left, right) = act.Hands(t);
            (_hands.Left, _hands.Right) = (new() { Target = Tent.ToGlobal(left), Weight = w, Reach = 0.15f }, new() { Target = Tent.ToGlobal(right), Weight = w, Reach = 0.15f });
            _mallet.Visible = act.Blows > 0 && !Back;
            if (_mallet.Visible)
            {
                // Its head over the peg, the handle toward the hand
                Vector3 grip = Tent.ToGlobal(right), peg = Tent.ToGlobal(act.Look(t)) with { Y = grip.Y };
                _mallet.LookAtFromPosition(grip, peg + Vector3.Up * 0.25f * Mathf.Max(grip.Y - Tent.GlobalPosition.Y - 0.35f, 0f), Vector3.Up);
            }
        }
        else (_hands.Left.Weight, _hands.Right.Weight) = (w, w);
    }

    private void Mallet()
    {
        AddChild(_mallet = new Node3D { Name = "Mallet", TopLevel = true, Visible = false });
        var wood = GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres");
        _mallet.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.014f, Height = 0.32f, RadialSegments = 6 }, MaterialOverride = wood, Position = new(0f, 0f, -0.08f), RotationDegrees = new(90f, 0f, 0f) });
        _mallet.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 0.16f, RadialSegments = 8 }, MaterialOverride = wood, Position = new(0f, 0f, -0.22f) });
    }

    private static float Facing(Vector3 way) => Mathf.Atan2(-way.X, -way.Z);
    private void Turn(Vector3 way, float fast, float dt)
    {
        // way is in the tent's space
        _yaw = Mathf.LerpAngle(_yaw, Facing(Tent.GlobalBasis * way), 1f - Mathf.Exp(-fast * dt));
        Player.Rotation = new(0f, _yaw, 0f);
    }

    private void Stand(Vector3 at)
    {
        Vector3 spot = Tent.ToGlobal(at with { Y = 0f });
        var ray = PhysicsRayQueryParameters3D.Create(spot + Vector3.Up * 1f, spot + Vector3.Down * 1.5f, 1);
        ray.Exclude = [Player.GetRid()];
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        if (hit.Count > 0 && ((Node)hit["collider"].AsGodotObject()).IsInGroup("ground")) spot.Y = hit["position"].AsVector3().Y;
        Player.GlobalPosition = spot;
    }

    // ---------- the camera ----------
    private float Reach => Mathf.Max(Kind.Floor.X, Kind.Floor.Y) * 0.9f + 3.4f;

    // Round the tent after the player, a little to one side of them, and nearer where something stands in the way
    private void Film(float dt)
    {
        Vector3 who = Tent.ToLocal(Player.GlobalPosition);
        if ((_look -= dt) < 0f) { _look = 0.5f; Choose(who); }
        _tall = Mathf.Lerp(_tall, _high, 1f - Mathf.Exp(-1.2f * dt));
        bool inside = Kind.Covers(new(who.X, who.Z));
        if (!inside) _angle = Mathf.LerpAngle(_angle, Mathf.Atan2(who.X, who.Z) + _side, 1f - Mathf.Exp(-0.55f * dt));
        if (Tent.Raised > 0.5f) Tent.CutAway(inside);
        Vector3 middle = Tent.ToGlobal(new Vector3(who.X, 0f, who.Z) * 0.45f + Vector3.Up * 0.95f);
        Vector3 way = Tent.GlobalBasis * new Vector3(Mathf.Sin(_angle), _tall, Mathf.Cos(_angle)).Normalized();
        var ray = PhysicsRayQueryParameters3D.Create(middle, middle + way * Reach, 1);
        ray.Exclude = [Player.GetRid()];
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        float free = hit.Count > 0 ? Mathf.Max(middle.DistanceTo(hit["position"].AsVector3()) - 0.3f, 1.5f) : Reach;
        _far = free < _far ? free : Mathf.Lerp(_far, free, 1f - Mathf.Exp(-1.5f * dt));
        _camera.LookAtFromPosition(middle + way * _far, middle);
    }

    private float _tall = 0.42f;

    // The side of the player to film from: the one it is on, unless something big is in between there and not elsewhere
    private void Choose(Vector3 who)
    {
        float round = Mathf.Atan2(who.X, who.Z);
        foreach (var (side, high) in new[] { (_side, 0.42f), (-_side, 0.42f), (_side, 1f), (-_side, 1f) })
            if (Clear(who, round + side, high)) { (_side, _high) = (side, high); return; }
    }

    private bool Clear(Vector3 who, float angle, float high)
    {
        Vector3 eye = Tent.ToGlobal(new Vector3(who.X, 0f, who.Z) * 0.45f + Vector3.Up * 0.95f + new Vector3(Mathf.Sin(angle), high, Mathf.Cos(angle)).Normalized() * Reach);
        if (Wagon != null && high < 0.9f)
            foreach (var to in new[] { Player.GlobalPosition, Tent.GlobalPosition })
                if (Geometry3D.GetClosestPointToSegment(Wagon.GlobalPosition, eye with { Y = Wagon.GlobalPosition.Y }, to with { Y = Wagon.GlobalPosition.Y }).DistanceTo(Wagon.GlobalPosition) < 2.6f) return false;
        var ray = PhysicsRayQueryParameters3D.Create(Player.GlobalPosition + Vector3.Up, eye, 1);
        ray.Exclude = [Player.GetRid()];
        return GetWorld3D().DirectSpaceState.IntersectRay(ray).Count == 0;
    }

    // ---------- the end ----------
    public override void _Input(InputEvent e)
    {
        if (Over || _gone < Deaf || !(e.IsActionPressed("ui_accept") || e.IsActionPressed(ButtonMap.Id(DemoPlayer.InteractAction)) || e.IsActionPressed(ButtonMap.Id("jump")))) return;
        GetViewport().SetInputAsHandled();
        Skip();
    }

    // Everything as it is at the end
    public void Skip()
    {
        if (Over) return;
        foreach (var act in Back ? Enumerable.Reverse(_acts) : _acts) act.Set(Back ? 0f : 1f);
        Stand(_end);
        Player.Rotation = new(0f, Facing(Tent.GlobalBasis * ((Doing == Job.Bed ? Kind.BedAt : Vector3.Zero) - _end)), 0f);
        GiveBack();
        QueueFree();
        Then?.Invoke();
    }

    private void GiveBack()
    {
        Over = true;
        if (IsInstanceValid(_hands)) _hands.QueueFree();
        if (IsInstanceValid(_bend)) _bend.QueueFree();
        if (IsInstanceValid(Tent)) { Tent.Body.CollisionLayer = _solid; Tent.CutAway(false); }
        if (!IsInstanceValid(Player)) return;
        _body.SpeedScale = 1f;
        Player.HitSounds.ProcessMode = ProcessModeEnum.Inherit;
        _still.Release();
    }

    public override void _ExitTree() { if (!Over) GiveBack(); }
}

// Bends the back forward on top of whatever clip is playing
public partial class BackBend : SkeletonModifier3D
{
    public float Degrees { get; set; }
    private int[] _bones;

    public override void _ProcessModificationWithDelta(double delta)
    {
        var skeleton = GetSkeleton();
        _bones ??= [.. new[] { "Spine", "Spine1", "Spine2" }.Select(name => TalkMotion.Bone(skeleton, name)).Where(i => i >= 0)];
        if (Mathf.Abs(Degrees) < 0.1f) return;
        foreach (int bone in _bones)
        {
            var pose = skeleton.GetBoneGlobalPose(bone);
            pose.Basis = new Basis(Vector3.Right, Mathf.DegToRad(Degrees / _bones.Length)) * pose.Basis;
            skeleton.SetBoneGlobalPose(bone, pose);
        }
    }
}
