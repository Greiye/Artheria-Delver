using System;
using Godot;
using ParkourClasses;
using ParkourSports;

// Half a basketball court east of the stat yard. Whoever steps on it is a Basketball Player until they step off again.
public partial class BasketballCourt : Node3D
{
    [Export] public DemoPlayer Player { get; set; }

    // Middle of the half-way line; the hoop is toward +Z
    public static readonly Vector3 Origin = new(34f, 0f, 50f);
    public const float Wide = 15.24f, Long = 14f, HoopAt = Long - 1.575f;
    private const float Behind = 1.5f, Stay = 0.8f;             // still the court behind the baseline, and how far out one stays on it
    private static readonly Color Boards = new(0.62f, 0.41f, 0.22f), Key = new(0.16f, 0.27f, 0.46f), Apron = new(0.2f, 0.24f, 0.3f), Line = new(0.94f, 0.94f, 0.9f);

    public Hoop Hoop { get; private set; }
    public Basketball Ball { get; private set; }
    public Passer Mate { get; private set; }
    public BasketballKit Kit { get; private set; }              // while the player is on
    private BallHands _hands;

    public static TestStations.Station[] Stations() =>
    [
        new("Basketball court", "The court makes you a Basketball Player until you leave. {class_lb} calls for the ball. Hold {class_x}, let go in the green. The right stick is for dribble moves", 10, Origin + new Vector3(6.6f, 0.1f, 0.4f), Mathf.Pi),
    ];

    public override void _Ready()
    {
        Position = Origin;
        ProcessPhysicsPriority = -11;       // ahead of the player
        Floor();
        AddChild(Hoop = new Hoop { Position = Vector3.Back * HoopAt });
        AddChild(Ball = new Basketball { Position = new Vector3(3.5f, 1.2f, 7f) });
        AddChild(Mate = new Passer { Model = GD.Load<PackedScene>("res://demo/models/soldier.glb"), Position = new Vector3(4.8f, 0.05f, 7.5f), Ball = Ball, Spot = Origin + new Vector3(4.8f, 0f, 7.5f), InPlay = at => On(at, 1f) });
        CombatDummy.DressSoldier(Mate.Body, new Color(0.15f, 0.45f, 0.95f), new Color(0.9f, 0.9f, 0.92f));
        Hoop.Watch(Ball);
        Mate.Give();
        Ball.Bounced += (at, hard, on) =>
        {
            float loud = Mathf.Clamp(hard * 1.6f - 11f, -18f, 0f);
            if (on == "rim") Player.HitSounds.Play("stick_metal", at, loud - 2f, 0.75f);
            else Player.HitSounds.Play(on is "board" or "post" ? "ball_board" : "ball_bounce", at, loud);
        };
        Hoop.Swished += _ => Player.HitSounds.Play("ball_net", Hoop.Ring, -3f);
        // Saved in the middle of a game, the class is still the player's own. After the menu, which has this key first
        Callable.From(() => OptionsStore.Register("class", () => Player.HomeClass, name => Player.UseClass(name.AsString()))).CallDeferred();
        Mate.Passed += () => Player.HitSounds.Play("swing", Mate.CatchPoint, -12f, 1.2f);
    }

    public override void _ExitTree() { if (Kit != null) Leave(); }

    public static bool On(Vector3 at, float margin = 0f)
        => at - Origin is var p && Mathf.Abs(p.X) <= Wide * 0.5f + margin && p.Z >= -margin && p.Z <= Long + Behind + margin && p.Y is > -1f and < 6f;

    public override void _PhysicsProcess(double delta)
    {
        if (Player == null) return;
        if (Kit == null)
        {
            if (On(Player.GlobalPosition) && Player.Classes.Self.IsAlive && Player.Motor.FreeToAct && Player.IsOnFloor()) Enter();
            return;
        }
        if (!On(Player.GlobalPosition, Stay)) { Leave(); return; }
        // Another class picked in the menu is for afterwards
        if (Player.Classes.Kit != Kit) Player.BorrowClass(Kit);
        // Always ready to play here, there is nothing to draw
        if (!Player.Classes.InCombat) { Free(); if (Player.Classes.Self.IsAlive) Player.Classes.Engage(null); }
        if (!Player.Classes.KitHasButtons) Free();      // limp, or on the floor
        TurnView((float)delta);
    }

    private void Enter()
    {
        Kit = new BasketballKit { Ball = Ball, Hoop = Hoop, Mate = Mate, Front = () => (Player.Visual.GlobalBasis.Z with { Y = 0f }).Normalized(), UsesPad = () => Player.UsingPad };
        Kit.Driven += Drive;
        _hands = new BallHands { Kit = Kit, Ik = Player.Weapons.Ik, Skeleton = Player.Weapons.Skeleton };
        Kit.Hands = _hands;
        Player.BorrowClass(Kit);
        Player.AddChild(_hands);
        Player.Classes.Engage(null);
        Mate.Friend = Player;
        Player.Flash("Basketball Player");
    }

    private void Leave()
    {
        var kit = Kit;
        (Kit, Mate.Friend) = (null, null);
        _hands.QueueFree();
        Free();
        Player.ReturnClass();
        kit.Driven -= Drive;
        Player.Flash($"Back to {(Player.HomeClass == "None" ? "no class" : Player.HomeClass)}");
    }

    private void Drive()
    {
        (Player.WipVelocity, Player.WipOwnsVertical) = (Kit?.Drive, Kit is { Airborne: true });
        (Player.WipClip, Player.WipClipAt) = (Kit?.Clip, Kit?.ClipAt ?? 0f);
        Player.WipVisualPose = Kit is { Twist: not 0f } ? new Quaternion(Vector3.Up, Kit.Twist) : null;
    }

    private void Free()
    {
        (Player.WipVelocity, Player.WipOwnsVertical, Player.WipClip, Player.WipClipAt, Player.WipVisualPose) = (null, false, null, 0f, null);
    }

    // As on television: the view stays behind whoever has the ball, looking at the hoop. A mouse is left alone but for a shot
    private void TurnView(float dt)
    {
        if (!Kit.HasBall && !Kit.Squares) return;
        Vector3 to = (Hoop.GlobalPosition - Player.GlobalPosition) with { Y = 0f };
        bool shot = Kit.Squares;
        if (!shot && (!Player.UsingPad || !BasketballKit.Rules.HoopCamera || to.Length() < 2f)) return;
        if (to.Length() < 0.4f) return;
        Player.Rotation = new Vector3(0f, Mathf.LerpAngle(Player.Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 1f - Mathf.Exp(-(shot ? 14f : 2.5f) * dt)), 0f);
    }

    // --- the floor

    private void Floor()
    {
        // Joins the stat yard's slab at x = 20
        YardSign.Box(this, new Vector3(-1.5f, -0.25f, 7.5f), new Vector3(25f, 0.5f, 19f), Apron, collide: true);
        YardSign.Box(this, new Vector3(0f, 0.005f, Long * 0.5f), new Vector3(Wide, 0.01f, Long), Boards);
        const float high = 0.013f, w = 0.05f, key = 4.9f, free = 5.8f;
        void Stripe(float x, float z, float sx, float sz) => YardSign.Box(this, new Vector3(x, high, z), new Vector3(sx, 0.012f, sz), Line);
        YardSign.Box(this, new Vector3(0f, 0.009f, Long - free * 0.5f), new Vector3(key, 0.012f, free), Key);
        foreach (int s in new[] { -1, 1 })
        {
            Stripe(s * Wide * 0.5f, Long * 0.5f, w, Long);
            Stripe(s * key * 0.5f, Long - free * 0.5f, w, free);
        }
        Stripe(0f, 0f, Wide, w);
        Stripe(0f, Long, Wide, w);
        Stripe(0f, Long - free, key, w);
        Arc(new(0f, Long - free), 1.8f, Mathf.Pi, Mathf.Tau, w, high);
        Arc(new(0f, 0f), 1.8f, 0f, Mathf.Pi, w, high);
        Arc(new(0f, HoopAt), ShotMath.ThreeLine, Mathf.Pi - 0.23f, Mathf.Tau + 0.23f, w, high);
        YardSign.Sign(this, new Vector3(-Wide * 0.5f - 1f, 2.4f, 1f), "Basketball court\nEveryone here is a Basketball Player", 44, YardSign.Paint);
        YardSign.Post(this, new Vector3(-Wide * 0.5f - 1f, 0f, 1f), 2.1f);
    }

    private void Arc(Vector2 middle, float radius, float from, float to, float wide, float high)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.TriangleStrip);
        tool.SetNormal(Vector3.Up);
        const int parts = 48;
        for (int i = 0; i <= parts; i++)
        {
            float a = Mathf.Lerp(from, to, i / (float)parts);
            var way = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            tool.AddVertex(new Vector3(middle.X, high + 0.006f, middle.Y) + way * (radius - wide * 0.5f));
            tool.AddVertex(new Vector3(middle.X, high + 0.006f, middle.Y) + way * (radius + wide * 0.5f));
        }
        AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = new StandardMaterial3D { AlbedoColor = Line, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.9f } });
    }
}
