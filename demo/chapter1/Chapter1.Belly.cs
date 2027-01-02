using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// Floor 2 as a level: three areas between the landing and the guardian, each with a safe way and a quick one, all placed by hand.
//   The broken causeway   stepping pillars on the right, two long jumps on the left
//   The scythe gallery    a line of things to vault and slide under, which builds the speed for what comes next. Or walk round them
//   The leap              a gap that takes momentum to clear, or a shelf along the left wall
// At the end of the gallery someone who can climb comes down through the roof and gives chase. Past the gate they are shut out.
public partial class Chapter1
{
    public const float FirstEdge = 12.5f, SecondArea = 22.5f, LeapFrom = 41f, LeapTo = 49.6f, GateAt = 54.6f;
    private const float Ground = -12f, Bottom = -17f;
    public static readonly Vector3 Hole = new(0.8f, Ground, 27f);           // under the opening in the roof

    public Company Company { get; private set; }
    public ClassEnemy Chaser { get; private set; }
    public CameraShot Shot { get; private set; }
    public bool GateShut { get; private set; }
    public int PitFalls { get; private set; }

    private readonly EnemyTuning _hunter = new EnemyTuning { GetUp = true, Sight = 60f, Speed = 1.25f, Mind = false, Health = 0.8f }.Eased();
    private Route _belly;
    private Node3D _gate;
    private bool _chased;
    private int _reached;

    public Company Gather() => Company = IsInstanceValid(Company) ? Company : Company.Join(Player);
    public void Find(int gold) => Gold += gold;

    // ---------- the three areas ----------
    private void BuildAreas(CaveKit kit)
    {
        Paving(kit, -7.8f, 7.8f, 3f, FirstEdge, Ground, 2.2f, 0.95f);
        Paving(kit, -7.8f, 7.8f, SecondArea, LeapFrom, Ground, 2.2f, 0.95f);
        Paving(kit, -7.8f, 7.8f, LeapTo, 75f, Ground, 2.2f, 0.95f);
        foreach (var (from, to) in new[] { (FirstEdge, SecondArea), (LeapFrom, LeapTo) })
        {
            float middle = (from + to) / 2f, along = to - from;
            Paving(kit, -8f, 8f, from - 0.5f, to + 0.5f, Bottom, 2f, 0.6f);
            foreach (int s in new[] { -1, 1 }) kit.Block(new(s * 8.3f, (Ground + Bottom) / 2f, middle), new(1f, 5f, along + 1f), solid: true, moss: 0.8f);
            foreach (float z in new[] { from - 0.45f, to + 0.45f }) kit.Block(new(0f, (Ground + Bottom) / 2f - 0.55f, z), new(15.8f, 4f, 0.8f), solid: true, moss: 0.8f);
        }

        // The broken causeway
        foreach (float z in new[] { 14.9f, 17.5f, 20.1f }) Island(kit, -4f, z, 2.6f, 1.5f);
        Island(kit, 4.2f, 17.5f, 3.2f, 1.9f);
        Mark(new(4.2f, 0f, FirstEdge - 0.15f), 3f, true); Mark(new(4.2f, 0f, 16.7f), 3f, true); Mark(new(4.2f, 0f, SecondArea + 0.15f), 3f, true);
        Mark(new(-4f, 0f, FirstEdge - 0.15f), 2.4f, false); foreach (float z in new[] { 14.3f, 16.9f, 19.5f }) Mark(new(-4f, 0f, z), 2.4f, false);

        // The scythe gallery: over, under, over, and off at a run
        kit.Block(new(0.6f, Ground + 0.4f, 27.5f), new(4.6f, 0.8f, 0.4f), solid: true, moss: 0.5f);
        kit.Block(new(0.6f, Ground + 2.1f, 31f), new(4.6f, 2f, 0.6f), solid: true, moss: 0.7f);
        foreach (int s in new[] { -1, 1 }) kit.Pillar(new(0.6f + s * 2.7f, Ground, 31f), 0.6f, 3.4f);
        kit.Block(new(0.6f, Ground + 0.45f, 34.5f), new(4.6f, 0.9f, 1f), solid: true, moss: 0.5f);
        foreach (var (z, y) in new[] { (27.28f, 0.82f), (30.68f, 1.12f), (33.98f, 0.92f) }) Mark(new(0.6f, y, z), 4.4f, true);

        // The leap
        Mark(new(0.6f, 0f, LeapFrom - 0.15f), 4.4f, true); Mark(new(0.6f, 0f, LeapTo + 0.15f), 4.4f, true);
        kit.Block(new(6.3f, Ground - 0.4f, 42.9f), new(2.2f, 0.8f, 4f), solid: true, moss: 0.8f);
        kit.Block(new(6.3f, Ground - 0.4f, 47.9f), new(2.2f, 0.8f, 3.6f), solid: true, moss: 0.8f);
        Mark(new(6.3f, 0f, LeapFrom - 0.15f), 2f, false); Mark(new(6.3f, 0f, 44.7f), 2f, false); Mark(new(6.3f, 0f, 46.2f), 2f, false);
        kit.Block(new(-6.5f, -8.2f, 45.5f), new(1.8f, 0.4f, 11f), solid: true, moss: 0.9f);         // what the rope is good for

        // The gate hangs open until somebody has to be kept out
        AddChild(_gate = new Node3D { Name = "Gate", Position = new(0f, Raised, GateAt) });
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(15.6f, 5f, 0.4f) }, Position = Vector3.Up * 2.5f });
        var iron = CombatFx.Matt(new(0.16f, 0.15f, 0.14f), 0.6f);
        for (float x = -7.5f; x <= 7.5f; x += 0.75f) body.AddChild(new MeshInstance3D { Position = new(x, 2.5f, 0f), Mesh = new BoxMesh { Size = new(0.12f, 5f, 0.12f), Material = iron } });
        foreach (float y in new[] { 0.6f, 2.5f, 4.4f }) body.AddChild(new MeshInstance3D { Position = new(0f, y, 0f), Mesh = new BoxMesh { Size = new(15.6f, 0.14f, 0.16f), Material = iron } });
        _gate.AddChild(body);
    }

    private const float Raised = Ground + 6.2f;

    private static void Island(CaveKit kit, float x, float z, float wide, float along)
    {
        kit.Block(new(x, (Ground + Bottom) / 2f, z), new(wide, 5f, along), solid: true, moss: 0.7f);
    }

    // Paint that shows in the dark: amber for the quick way, pale for the safe one
    private void Mark(Vector3 at, float wide, bool quick) => AddChild(new MeshInstance3D
    {
        Position = at with { Y = Ground + at.Y + 0.012f }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        Mesh = new BoxMesh { Size = new(wide, 0.02f, 0.1f), Material = Beacon(quick ? new(1f, 0.5f, 0.12f) : new(0.35f, 0.55f, 0.6f)) },
    });

    // The way through for whoever comes along, and for whoever comes after
    private Route BellyRoute()
    {
        var route = new Route();
        int At(float x, float z) => route.Stop(GlobalPosition + new Vector3(x, Ground, z));
        int land = At(0f, 8f), step = At(-4f, 11.8f), one = At(-4f, 14.9f), two = At(-4f, 17.5f), three = At(-4f, 20.1f), over = At(-4f, 23.2f), gallery = At(-3.4f, 27f), side = At(-3.6f, 34f),
            middle = At(0.5f, 37.5f), shelf = At(6.3f, 40f), brink = At(6.3f, 44.3f), next = At(6.3f, 47.3f), past = At(6.3f, 51.4f), leap = At(1f, 40.2f), landed = At(1f, 51.4f), hall = At(0f, 57f);
        route.Join(land, step);
        foreach (var (a, b) in new[] { (step, one), (one, two), (two, three), (three, over) }) route.Join(a, b, RouteMove.Jump);
        foreach (var (a, b) in new[] { (over, gallery), (gallery, side), (side, middle), (middle, shelf), (middle, leap), (leap, shelf), (shelf, brink), (next, past), (past, hall), (landed, hall) }) route.Join(a, b);
        route.Join(brink, next, RouteMove.Jump);
        route.Join(leap, landed, RouteMove.Jump);       // only for whoever can jump that far; the rest go on to the shelf, or they turn round halfway for ever
        return route;
    }

    // ---------- what happens there ----------
    private void EnterBelly()
    {
        _belly ??= BellyRoute();
        Gather().Take(_belly, () => Now == Phase.Floor2 ? GlobalPosition + new Vector3(0f, Ground, 57f) : null, () => _pickups.Select(p => GlobalPosition + p.At));
        Company.Bring();
        Company.Say("belly", "Still in one piece? Steps on the right. If you're in a hurry, jump it on the left.");
        Vector3 here = GlobalPosition;
        Shot = CameraShot.Play(Player, this, 5f, null,
            (here + new Vector3(-3.5f, -6.7f, 53f), here + new Vector3(1f, -11.8f, 40f)),
            (here + new Vector3(-4.4f, -6.7f, 32f), here + new Vector3(0.5f, -12.5f, 19f)),
            (here + new Vector3(1.2f, -9.6f, 4.6f), here + new Vector3(0f, -11f, 14f)));
    }

    private void BellyTick(float dt)
    {
        if (Now is not (Phase.Floor2 or Phase.Golem or Phase.Gold or Phase.Floor3)) return;
        Drops();
        if (Now is not (Phase.Floor2 or Phase.Golem)) return;
        if (_reached == 0 && At.Z > SecondArea + 0.4f && Player.IsOnFloor() && At.Y > Ground - 0.5f)
        {
            _reached = 1;
            Player.Checkpoint(GlobalPosition + new Vector3(2f, Ground + 0.2f, SecondArea + 1f), Mathf.Pi);
            Company?.Say("gallery", "Keep moving and don't slow down. There's a big gap at the end.");
        }
        if (_reached == 1 && At.Z is > 38.2f and < LeapFrom + 1f && Player.IsOnFloor()) { _reached = 2; Player.Checkpoint(GlobalPosition + new Vector3(3f, Ground + 0.2f, 39f), Mathf.Pi); }
        if (!_chased && _reached >= 1 && At.Z is > 32.6f and < LeapFrom) Chase();
        if (_reached < 3 && At.Z > GateAt + 1.2f && At.Y > Ground - 0.5f && Player.IsOnFloor())
        {
            _reached = 3;
            Player.Checkpoint(GlobalPosition + new Vector3(0f, Ground + 0.2f, GateAt + 2.4f), Mathf.Pi);
            if (Hunted) ShutGate();
        }
    }

    public bool Hunted => IsInstanceValid(Chaser) && Chaser.Combatant.IsAlive;

    // Down a pit: back to the last safe spot, out of breath. An enemy that goes down is gone
    private void Drops()
    {
        if (At.Y < Ground - 2.2f && At.Z is > FirstEdge - 1f and < LeapTo + 1f && Self.IsAlive)
        {
            PitFalls++;
            var (stamina, health) = Chapter1Rules.TrapHit(Self.Stamina, Chapter1Rules.TrapPower(20f));
            Player.Respawn();
            StoneFloor.Mend(this);
            Self.Stamina -= stamina;
            if (health > 0f) Self.Take(new HitInfo { Damage = health, Unblockable = true });
            Say("", "Down the pit. Back to the last safe spot");
        }
        foreach (var foe in _foes)
            if (IsInstanceValid(foe) && foe.Combatant.IsAlive && foe.GlobalPosition.Y < GlobalPosition.Y + Bottom + 1.5f && foe.GlobalPosition.Z - GlobalPosition.Z < LeapTo + 1f)
                foe.Combatant.Take(new HitInfo { Damage = 9999f, Unblockable = true });
    }

    // The one enemy here who climbs and jumps. Slower than a sprint, quicker than a run
    private void Chase()
    {
        _chased = true;
        Chaser = Player.MakeFoe("Rogue", GlobalPosition + Hole + Vector3.Up * 4.5f, new EnemySquad(_hunter) { Spares = Player.OffLimits }, Mathf.Pi);
        CombatDummy.DressSoldier(Chaser, new(0.55f, 0.06f, 0.05f), new(0.1f, 0.1f, 0.12f));
        Chaser.Runner = new RouteRunner(Chaser, _belly) { MaxJump = 12f, Pause = 0.35f };
        Chaser.Brain.Notice(Self);
        _foes.Add(Chaser);
        Company?.Shout("chase", "Behind us! That one can climb. Run!");
        Say("Runner", "Get past the gate, or turn and fight");
    }

    private void ShutGate()
    {
        GateShut = true;
        var fall = CreateTween();
        fall.TweenProperty(_gate, "position:y", Ground, 0.45f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        fall.TweenCallback(Callable.From(() => { Player.Camera.Knock(1f); Player.HitSounds.Play("slam", _gate.GlobalPosition + Vector3.Up, 6f, 0.7f); }));
        if (Chaser.GlobalPosition.Z - GlobalPosition.Z > GateAt - 0.6f) return;       // came through as well: a fight it is
        Chaser.Runner.LetGo();
        Chaser.Runner = null;
        var chaser = Chaser;
        GetTree().CreateTimer(4f, processAlways: false).Timeout += () => { if (IsInstanceValid(chaser)) { _foes.Remove(chaser); chaser.QueueFree(); } };
        Chaser = null;
        Company?.Bring();
        Company?.Say("gate", "That'll hold it. I hope there's another way out.");
    }
}
