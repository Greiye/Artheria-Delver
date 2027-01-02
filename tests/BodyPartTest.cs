using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Headless test of health for each body part: the rules, where hits land, what a hurt limb does, and the switch.
// Run: godot --headless --fixed-fps 60 --path . res://tests/body_part_test.tscn
public partial class BodyPartTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f), Near = Vector3.Forward * 1.2f;    // empty floor, facing -Z
    private const float Never = 0.95f;      // a roll nothing bleeds or breaks on

    private DemoPlayer _player;
    private Node3D _scene;
    private CombatDummy _foe;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private float Dealt => Foe.MaxHealth - Foe.Health;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => Never;
        Organs.Rules.Blunt = false;      // damage as it is written. What blunt blows do is in organ_test
        try
        {
            Rules();
            await Points();
            await Blows();
            await Sword();
            await Falls();
            await HurtLimbs();
            await Healing();
            await Marks();
            await Sliders();
            await Switch();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Rules()
    {
        Check("Each part's middle is on that part", Wounds.All.All(z => Wounds.At(Wounds.Middle(z)) == z), "all six");

        var w = new Wounds();
        w.Take(100f, Wounds.All, false, false);
        Check("A blast is shared out", Near01(w.Health(BodyZone.Torso), 0.65f) && Near01(w.Health(BodyZone.LeftLeg), 40f / 60f) && Near01(w.Health(BodyZone.Head), 35f / 40f), w.Summary());

        w.Reset();
        Wounds.Roll = () => 0f;
        w.Take(20f, [BodyZone.LeftArm], true, false);
        bool heavy = w.Bleed(BodyZone.LeftArm) == 2 && w.Broken(BodyZone.LeftArm);
        string said = w.Summary();
        float lost = 0f;
        for (int i = 0; i < 600; i++) lost += w.Tick(1f / 60f);
        bool eased = w.Bleed(BodyZone.LeftArm) <= 1;
        for (int i = 0; i < 1210; i++) lost += w.Tick(1f / 60f);
        Check("A deep cut bleeds, eases and clots", heavy && eased && !w.Bleeding && lost is > 35f and < 37f, $"{said}; lost {lost:0.0}");

        w.Reset();
        w.Take(20f, [BodyZone.LeftArm], false, false);
        Check("A blow doesn't bleed", !w.Bleeding && w.Broken(BodyZone.LeftArm), w.Summary());

        Wounds.Roll = () => Never;
        w.Reset();
        w.Take(60f, [BodyZone.RightLeg], false, false);
        Check("A crippled limb is broken", w.Crippled(BodyZone.RightLeg) && w.Broken(BodyZone.RightLeg) && w.LegsHurt == 1 && w.ArmsHurt == 0, w.Summary());
        for (int i = 0; i < 21; i++) w.Mend(1f);
        Check("And mends in time", w.LegsHurt == 0 && w.Summary() == "", "20 s");
    }

    private async Task Points()
    {
        // Facing the player, so their right is on the player's left
        foreach (float yaw in new[] { Mathf.Pi, 0f, 1f })
        {
            await Face(Near, yaw);
            bool all = true;
            foreach (var zone in Wounds.All) all &= Foe.ZoneAt(Foe.PointOn(zone)) == zone;
            Check($"Parts turn with the body, {yaw:0.0}", all, "all six");
        }
        await Face(Near);
        Vector3 at = _foe.GlobalPosition, front = Vector3.Back * 0.35f;
        foreach (var (offset, zone, dealt) in new[] { (new Vector3(0f, 1.65f, 0f), BodyZone.Head, 20f), (new Vector3(0f, 1.2f, 0f), BodyZone.Torso, 10f),
            (new Vector3(-0.28f, 1.2f, 0f), BodyZone.RightArm, 6f), (new Vector3(0.28f, 1.2f, 0f), BodyZone.LeftArm, 6f), (new Vector3(-0.1f, 0.5f, 0f), BodyZone.RightLeg, 6f) })
        {
            Foe.Restore();
            float told = _foe.TakeHit(10f, at + offset + front, Vector3.Forward);
            Check($"A shot at the {Wounds.Name(zone)}", Foe.LastHit == zone && Dealt == dealt && told == dealt && Foe.Wounds.Health(zone) < 1f && Wounds.All.Count(z => Foe.Wounds.Health(z) < 1f) == 1, $"{Foe.LastHit}, {Dealt} of 100");
        }
        foreach (float turn in new[] { -50f, -35f, 35f, 50f, 145f, 180f, 215f })
        {
            Vector3 way = Vector3.Forward.Rotated(Vector3.Up, Mathf.DegToRad(turn));
            bool all = true;
            string on = "";
            foreach (var zone in Wounds.All)
            {
                Foe.Restore();
                Vector3 aimed = Foe.PointOn(zone), off = aimed - at with { Y = aimed.Y };
                float along = off.Dot(way);     // back along the shot to the skin, 0.35 m from the middle
                _foe.TakeHit(10f, aimed - way * (along + Mathf.Sqrt(along * along - off.LengthSquared() + 0.1225f)), way);
                all &= Foe.LastHit == zone;
                on += $"{Foe.LastHit} ";
            }
            Check($"Shots from {turn:0} degrees round land where they were aimed", all, on);
        }
        Foe.Restore();
        _foe.TakeHit(10f, at + new Vector3(0.35f, 1.2f, 0f), Vector3.Left);
        Check("From the side, the arm is in the way", Foe.LastHit == BodyZone.LeftArm, $"{Foe.LastHit}");
        Foe.Restore();
        _foe.TakeHit(10f, Vector3.Zero, Vector3.Forward);
        Check("A hit from nowhere is on the torso", Foe.LastHit == BodyZone.Torso && Dealt == 10f, $"{Foe.LastHit}");

        Wounds.Roll = () => 0f;
        Foe.Restore();
        _foe.TakeBlow(20f, Foe.PointOn(BodyZone.LeftArm), Vector3.Forward);
        bool dry = !Foe.Wounds.Bleeding && Foe.Wounds.Broken(BodyZone.LeftArm);
        _foe.TakeHit(20f, Foe.PointOn(BodyZone.RightArm), Vector3.Forward);
        Check("A hammer breaks, a knife cuts", dry && Foe.Wounds.Bleed(BodyZone.RightArm) == 2, Foe.Wounds.Summary());
        Wounds.Roll = () => Never;

        foreach (bool front_ in new[] { false, true })
        {
            Foe.Restore();
            (Foe.Floored, Foe.FaceDown) = (2f, front_);
            Vector3 head = Foe.PointOn(BodyZone.Head) - at;
            Check($"Lying on the {(front_ ? "front" : "back")}", head.Y < 0.3f && head.Dot(Foe.Facing) * (front_ ? 1f : -1f) > 1.4f && Foe.ZoneAt(at + head) == BodyZone.Head, $"the head is {head}");
        }

        foreach (var (high, zone) in new[] { (1.62f, BodyZone.Head), (1.2f, BodyZone.Torso), (0.4f, BodyZone.LeftLeg) })
        {
            await Face(Vector3.Forward * 4f);
            Vector3 from = _player.GlobalPosition + new Vector3(zone == BodyZone.LeftLeg ? 0.1f : 0f, high, -0.6f);
            Projectile.Fire(new Projectile { Source = Self, Velocity = Vector3.Forward * 40f, Hit = new HitInfo { Damage = 10f } }, from, null);
            await Until(() => Dealt > 0f, 60);
            Check($"An arrow in the {Wounds.Name(zone)}", Foe.LastHit == zone, $"{Foe.LastHit}, {Dealt} of 100");
        }
    }

    private async Task Blows()
    {
        _player.UseClass("Fighter");
        foreach (var (pitch, zone, dealt) in new[] { (15f, BodyZone.Head, 16f), (0f, BodyZone.Torso, 8f), (-20f, BodyZone.LeftArm, 5f), (-36f, BodyZone.LeftLeg, 5f) })
        {
            await Face(Near);
            Look(pitch);
            Classes.Tick(0f, Vector3.Zero);
            Classes.Striker.Begin(new Strike(1.5f, 1.6f, 8f, 0.05f, 0.1f));
            await Until(() => Dealt > 0f, 30);
            Check($"Looking {pitch:0} degrees up strikes the {Wounds.Name(zone)}", Foe.LastHit == zone && Dealt == dealt, $"{Foe.LastHit}, {Dealt}");
        }
        await Face(Near);
        Classes.Striker.Begin(new Strike(1.5f, 1.6f, 7f, 0.05f, 0.1f) { Clip = "leg_sweep", On = Wounds.Legs });
        await Until(() => Dealt > 0f, 30);
        Check("A sweep hits both legs", Dealt == 7f && Wounds.Legs.All(z => Foe.Wounds.Health(z) < 1f) && Foe.Wounds.Health(BodyZone.Torso) == 1f, $"{Dealt}");

        await Face(Near);
        Self.Wounds.Take(50f, [BodyZone.RightArm], false, false);
        Classes.Striker.Begin(new Strike(1.5f, 1.6f, 10f, 0.05f, 0.1f));
        await Until(() => Dealt > 0f, 30);
        Check("A broken arm strikes weaker", Dealt == 8f, $"{Dealt} of 10");

        await Face(Near);
        Foe.Guarding = true;
        Foe.Take(new HitInfo { Source = Self, Direction = Vector3.Forward, Damage = 50f });
        Check("A guard costs the arms", Wounds.Arms.All(z => Foe.Wounds.Health(z) < 1f) && Foe.Wounds.Health(BodyZone.Torso) == 1f && Dealt == 10f, $"{Dealt}");

        await Face(Near);
        Area.Hit(Self, _foe.GlobalPosition + Vector3.Up, 2f, new HitInfo { Damage = 40f });
        Check("A blast hits every part", Dealt == 40f && Wounds.All.All(z => Foe.Wounds.Health(z) < 1f), $"{Dealt}");

        // Enemies go for any part
        Wounds.Roll = GD.Randf;
        await Face(Near, mode: DummyMode.Attack);
        var seen = new System.Collections.Generic.HashSet<BodyZone>();
        void Note(HitInfo hit, HitResult result, float damage) { if (Self.LastHit is { } z) seen.Add(z); Self.Restore(); }
        Self.Struck += Note;
        _foe.AttackEvery = 0.05f;
        await Until(() => seen.Count >= 3, 1500);
        Self.Struck -= Note;
        Check("Enemies hit different parts", seen.Count >= 3, string.Join(", ", seen));
        Wounds.Roll = () => Never;
        _player.UseClass("");
    }

    private async Task Falls()
    {
        await Face(Vector3.Forward * 6f);
        _player.Motor.Agility.Rating = 8;
        _player.GlobalPosition = Open + Vector3.Up * 6f;
        await Until(() => Self.Health < 100f, 300);
        Check("A fall is on the legs", Self.Health < 100f && Wounds.Legs.All(z => Self.Wounds.Health(z) < 1f) && Self.Wounds.Health(BodyZone.LeftArm) == 1f, $"health {Self.Health:0}, left leg {Self.Wounds.Health(BodyZone.LeftLeg):0.00}");
    }

    private async Task HurtLimbs()
    {
        async Task<float> Run(params BodyZone[] broken)
        {
            await Face(Vector3.Right * 6f);
            foreach (var z in broken) Self.Wounds.Take(60f, [z], false, false);
            Input.ActionPress("forward"); Input.ActionPress("sprint");
            await Frames(90);
            float speed = (_player.Velocity with { Y = 0f }).Length();
            Input.ActionRelease("forward"); Input.ActionRelease("sprint");
            return speed;
        }
        float well = await Run(), one = await Run(BodyZone.LeftLeg), two = await Run(Wounds.Legs);
        Check("Hurt legs are slow and don't sprint", one < well * 0.65f && two < one * 0.8f && two > 0.5f, $"{well:0.0}, {one:0.0}, {two:0.0} m/s");

        async Task<float> Jump(params BodyZone[] broken)
        {
            await Face(Vector3.Right * 6f);
            foreach (var z in broken) Self.Wounds.Take(60f, [z], false, false);
            float top = 0f, floor = _player.GlobalPosition.Y;
            Input.ActionPress("jump");
            for (int i = 0; i < 40; i++) { await Frames(1); if (i == 2) Input.ActionRelease("jump"); top = Mathf.Max(top, _player.GlobalPosition.Y - floor); }
            return top;
        }
        float high = await Jump(), limping = await Jump(BodyZone.LeftLeg), none = await Jump(Wounds.Legs);
        Check("No jump on two broken legs", high > 0.5f && limping > 0.5f && none < 0.1f, $"{high:0.0}, {limping:0.0}, {none:0.0} m");

        await Face(Near);
        await Frames(2);
        bool could = _player.Motor.Allows(MoveSet.Climbing);
        foreach (var z in Wounds.Arms) Self.Wounds.Take(60f, [z], false, false);
        await Frames(2);
        Check("No climbing with two broken arms", could && !_player.Motor.Allows(MoveSet.Climbing) && !_player.Motor.Allows(Maneuver.Mantle) && _player.Motor.Allows(MoveSet.Parkour), "climbing only");
        Check("And a shaky aim", _player.Weapons.Unsteady == 2.5f && _player.Weapons.Fumble == 1.6f, $"{_player.Weapons.Unsteady}, {_player.Weapons.Fumble}");

        Self.Restore();
        Foe.Wounds.Take(60f, [BodyZone.LeftLeg], false, false);
        bool limps = !Foe.Crawling && Foe.Limping && Foe.Pace == 0.7f;
        Foe.Wounds.Take(60f, [BodyZone.RightLeg], false, false);
        bool crawls = Foe.Crawling;
        Wounds.Rules.Crawl = false;
        Check("Enemies limp on one broken leg and crawl on two, or slow down", limps && crawls && !Foe.Crawling && Foe.Pace == 0.5f, $"{Foe.Pace}");
        Wounds.Rules.Crawl = true;
    }

    private async Task Healing()
    {
        await Face(Vector3.Right * 6f);
        Wounds.Roll = () => 0f;
        Self.Take(new HitInfo { Damage = 8f, At = Self.PointOn(BodyZone.Torso), Cuts = true });
        Wounds.Roll = () => Never;
        float after = Self.Health;
        _player.HealsTo = 1f;       // else it would stay as it is
        await Frames(500);
        bool drained = Self.Health < after - 3f && Self.Wounds.Bleeding;
        float low = Self.Health;
        await Frames(1300);
        _player.HealsTo = 1f / 3f;
        Check("Bleeding drains and holds healing back", drained && !Self.Wounds.Bleeding && Self.Health > low + 1f, $"{after:0.0}, {low:0.0}, then {Self.Health:0.0}");

        Self.Wounds.Take(60f, [BodyZone.LeftLeg], false, false);
        Self.Suffer(500f);
        await Until(() => Self.IsAlive, 600);
        Check("Whole again after a respawn", Self.IsAlive && Wounds.All.All(z => Self.Wounds.Health(z) == 1f) && Self.Wounds.LegsHurt == 0, Self.Wounds.Summary());

        await Face(Near);
        Foe.Take(new HitInfo { Source = Self, Damage = 100f, At = Foe.PointOn(BodyZone.Head) });
        await Until(() => Foe.IsAlive, 400);
        Check("So are enemies", Foe.IsAlive && Foe.Wounds.Health(BodyZone.Head) == 1f, "");
    }

    // The part is the one the blade touches, whichever side it comes from
    private async Task Sword()
    {
        _player.UseClass("Fighter");
        foreach (var (from, zones) in new (Vector2, BodyZone[])[]
        {
            (new(0f, 1f), [BodyZone.Head]), (Vector2.Zero, [BodyZone.Torso]), (new(0f, -1f), Wounds.Legs),
            (new(1f, 0f), [BodyZone.LeftArm, BodyZone.Torso, BodyZone.Head]), (new(-1f, 0f), [BodyZone.RightArm, BodyZone.Torso, BodyZone.Head]),
        })
        {
            await Face(Near);
            Look(0f);
            if (!Classes.Sword.Drawn) Classes.ToggleSword();
            var sword = Classes.Sword;
            await Frames(3);
            Input.ActionPress(ClassController.SteerAction);
            await Frames(3);
            Classes.SteerBy(from * 2000f * new Vector2(1f, -1f));
            await Frames(45);
            Wounds.Roll = () => 0f;
            sword.Swing();
            await Until(() => Dealt > 0f, 60);
            Wounds.Roll = () => Never;
            float want = Mathf.Round((from == Vector2.Zero ? sword.ThrustDamage : sword.Damage) * (Foe.LastHit is { } hit ? Foe.Wounds.Costs(hit) : 0f));
            Check($"A cut from {from} lands where the blade touches", Foe.LastHit is { } on && zones.Contains(on) && Mathf.Abs(Dealt - want) < 2f && Foe.Wounds.Bleed(on) > 0, $"{Foe.LastHit}, {Dealt}, expected {want}, {Foe.Wounds.Summary()}");
            Input.ActionRelease(ClassController.SteerAction);
            await Frames(40);
        }
        if (Classes.SwordOut) Classes.ToggleSword();
        _player.UseClass("");
    }

    // What a hit leaves on the body is on the part it hit, and goes with the wound
    private async Task Marks()
    {
        WoundMarks on = null;
        async Task Anew() { await Face(Near); on = _foe.FindChildren("*", "", true, false).OfType<WoundMarks>().First(); on.Clean(); }
        foreach (var zone in Wounds.All)
        {
            await Anew();
            Wounds.Roll = () => 0f;
            Foe.Take(new HitInfo { Source = Self, Damage = 16f, Direction = Vector3.Forward, On = [zone], Cuts = true, NeverKills = true });
            Wounds.Roll = () => Never;
            await Frames(2);
            var now = on.On(zone);
            Check($"A bullet marks the {Wounds.Name(zone)}", now.Cuts > 0.45f && now.Blood > 0.3f, $"{now}");
        }
        int Bloody() => on.Map.Used.Count(n => on.Painted[n * 4 + 2] > 150);
        int before = Bloody();
        await Frames(90);
        Check("The blood runs and soaks on", Bloody() > before + 10, $"{before} pixels, then {Bloody()}");

        int torn = on.Torn;
        Foe.Wounds.Reset();
        await Frames(12);
        Check("Cloth tears open, and stays torn once the wound has healed", torn > 4 && on.Torn == torn && on.On(BodyZone.RightLeg).Cuts == 0f, $"{torn} pixels, then {on.Torn}");

        async Task<float> Struck(int times, bool kick = false)
        {
            await Anew();
            for (int i = 0; i < times; i++) Foe.Take(new HitInfo { Source = Self, Damage = 12f, Direction = Vector3.Forward, At = Foe.PointOn(BodyZone.Torso), Kick = kick, NeverKills = true });
            return on.On(BodyZone.Torso).Blows;
        }
        int Wide() => on.Map.Used.Count(n => on.Painted[n * 4] > 8);
        float one = await Struck(1);
        int fist = Wide();
        float three = await Struck(3);
        Check("Blows in one place go darker", one > 0.05f && three > one * 2f && on.On(BodyZone.Torso).Cuts == 0f, $"{one:0.00}, then {three:0.00}");
        await Struck(1, true);
        Check("A kick's mark is larger than a punch's", Wide() > fist * 1.3f, $"{fist} and {Wide()} pixels");

        float was = on.On(BodyZone.Torso).Blows;
        Foe.Wounds.Mend(1f);
        await Frames(12);
        float faded = on.On(BodyZone.Torso).Blows;
        Foe.Wounds.Mend(60f);
        await Frames(12);
        Check("They fade as it heals", faded < was && on.On(BodyZone.Torso).Blows == 0f, $"{was:0.00}, {faded:0.00}, {on.On(BodyZone.Torso).Blows:0.00}");
        _foe.TakeHit(10f, Foe.PointOn(BodyZone.Torso), Vector3.Forward);
        WoundMarks.Enabled = false;
        await Frames(12);
        Check("They can be switched off", on.On(BodyZone.Torso) is { Blows: 0f, Cuts: 0f, Blood: 0f }, $"{on.On(BodyZone.Torso)}");
        WoundMarks.Enabled = true;

        // KORI has a face to hurt, and hands
        var mine = _player.FindChildren("*", "", true, false).OfType<WoundMarks>().First();
        var map = mine.Map;
        void Punch(Vector3 at) => Self.Take(new HitInfo { Source = Foe, Damage = 8f, Direction = -Self.Facing, At = at, NeverKills = true });
        mine.Clean();
        Punch(Self.PointOn(BodyZone.Head) + Self.Facing * 0.1f + Vector3.Up * 0.03f);
        map = mine.Map;
        bool Marked(int n) => mine.Painted[n * 4] + mine.Painted[n * 4 + 1] + mine.Painted[n * 4 + 2] > 0;
        for (int i = 0; i < 5; i++) Punch(Self.PointOn(BodyZone.Head) + Self.Facing * 0.1f + Vector3.Up * 0.03f);
        Check("A face shows blows", map != null && mine.On(BodyZone.Head).Blows > 0.2f, $"{mine.On(BodyZone.Head)}");
        Check("but not in the hair", map.Hair.Any(h => h) && map.Eye.Contains((byte)1) && map.Eye.Contains((byte)2) && !map.Used.Any(n => map.Hair[n] && Marked(n)), $"{map.Hair.Count(h => h)} pixels of hair, {map.Eye.Count(e => e > 0)} of eyes");
        Check("An eye that was hit squints", Mathf.Max(mine.Squint.Left, mine.Squint.Right) > 0.1f, $"{mine.Squint}");
        mine.Clean();
        Self.Take(new HitInfo { Source = Foe, Damage = 14f, Direction = -Self.Facing, At = Self.PointOn(BodyZone.Head) + Self.Facing * 0.1f, Cuts = true, Along = Vector3.Right, NeverKills = true });
        var cut = mine.On(BodyZone.Head);
        float health = Self.Wounds.Health(BodyZone.Head);
        Self.Wounds.Dress(true);
        Self.Wounds.Mend(90f);
        await Frames(12);
        Check("A cut on skin heals to a scar", mine.Scars > 0 && mine.On(BodyZone.Head).Blood == 0f, $"{mine.Scars} pixels from {cut}, head at {health:0.00}, hit in the {Self.LastHit}, now {mine.On(BodyZone.Head)} at {Self.Wounds.Health(BodyZone.Head):0.00}, enabled {WoundMarks.Enabled}, alive {Self.IsAlive}");

        // Mud from the floor side up, and off again in water
        await Anew();
        Foe.Floored = 2f;
        await Frames(70);
        float dust = Wounds.All.Max(z => on.On(z).Mud);
        Check("Falling on stone leaves some dust", dust is > 0.05f and < 0.6f, $"{dust:0.00}");
        on.Muddy(Foe.Body.GlobalPosition.Y, 1f, 0.12f);
        float mud = Wounds.All.Max(z => on.On(z).Mud);
        for (int i = 0; i < 90; i++) { Foe.Soak(); await Frames(1); }
        Check("Mud sticks, and water takes it off", mud > 0.3f && Wounds.All.Max(z => on.On(z).Mud) < mud * 0.3f, $"{mud:0.00}, then {Wounds.All.Max(z => on.On(z).Mud):0.00}");

        // What is painted on the body shows on the armor over it
        PlateArmor.Wear(on.Skeleton);
        await Frames(30);
        var plates = on.Skeleton.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(m => m.GetParent() is BoneAttachment3D p && p.Name.ToString().StartsWith("Plate_")).ToArray();
        Check("Armor shows the marks too", plates.Length > 10 && plates.All(p => p.GetSurfaceOverrideMaterial(0) is ShaderMaterial), $"{plates.Count(p => p.GetSurfaceOverrideMaterial(0) is ShaderMaterial)} of {plates.Length} pieces");
        PlateArmor.TakeOff(on.Skeleton);
    }

    // Each slider in the menu does what it says
    private async Task Sliders()
    {
        var menu = _scene.GetNode<PauseMenu>("PauseMenu");
        menu.Open();
        menu.Close();
        var page = menu.FindChildren("*", "CheckButton", true, false).OfType<CheckButton>().First(b => b.Text == "Health for each body part").GetParent();
        void Slide(string label, double to)
        {
            var row = page.FindChildren("*", "Label", true, false).OfType<Label>().First(l => l.Text.StartsWith(label)).GetParent();
            row.GetChildren().OfType<HSlider>().First().Value = to;
        }
        await Face(Near);
        Slide("Damage to the head", 300);
        Slide("Damage to arms", 100);
        _foe.TakeHit(10f, Foe.PointOn(BodyZone.Head), Vector3.Forward);
        float head = Dealt;
        _foe.TakeHit(10f, Foe.PointOn(BodyZone.LeftArm), Vector3.Forward);
        Check("Damage to head and limbs", head == 30f && Dealt == 40f, $"{head}, {Dealt - head}");

        var w = new Wounds();
        Slide("Toughness", 200);
        w.Take(60f, [BodyZone.LeftLeg], false, false);
        Check("Toughness", Near01(w.Health(BodyZone.LeftLeg), 0.5f), $"{w.Health(BodyZone.LeftLeg)}");
        w.Reset();
        Wounds.Roll = () => 0.2f;
        Slide("Chance to bleed", 0);
        Slide("Chance to break", 0);
        w.Take(110f, [BodyZone.LeftLeg], true, false);
        bool none = !w.Bleeding && !w.Broken(BodyZone.LeftLeg);
        Slide("Chance to bleed", 100);
        Slide("Chance to break", 300);
        w.Reset();
        w.Take(24f, [BodyZone.LeftLeg], true, false);
        Check("Bleeding and breaking", none && w.Bleeding && w.Broken(BodyZone.LeftLeg), w.Summary());
        Slide("Blood loss", 0);
        bool dry = w.Tick(1f) == 0f;
        Slide("Blood loss", 200);
        float lost = w.Tick(1f);
        Check("Blood loss", dry && lost > 1.1f, $"{lost} a second");
        w.Reset();
        w.Take(120f, [BodyZone.LeftLeg], false, false);
        Slide("Slowed", 0);
        bool free = w.Pace == 1f && w.LegsHurt == 0;
        Slide("Slowed", 150);
        Check("Slowed by wounds", free && Near01(w.Pace, 0.55f), $"{w.Pace}");
        Slide("Healing", 0);
        w.Mend(1f);
        float still = w.Health(BodyZone.LeftLeg);
        Slide("Healing", 500);
        w.Mend(1f);
        Check("Healing", still == 0f && Near01(w.Health(BodyZone.LeftLeg), 0.25f), $"{still}, {w.Health(BodyZone.LeftLeg)}");
        page.GetChildren().OfType<Button>().First(b => b.Text.StartsWith("Back to")).EmitSignal(BaseButton.SignalName.Pressed);
        Check("Back to the usual", Wounds.Rules is { HeadDamage: 2f, LimbDamage: 0.6f, Toughness: 1f, BleedChance: 1f, BloodLoss: 1f, BreakChance: 1f, Handicap: 1f, Healing: 1f }, "");
        Wounds.Roll = () => Never;
    }

    private async Task Switch()
    {
        await Face(Near);
        Foe.Wounds.Take(60f, [BodyZone.LeftLeg], false, false);
        var menu = _scene.GetNode<PauseMenu>("PauseMenu");
        var button = menu.FindChildren("*", "CheckButton", true, false).OfType<CheckButton>().First(b => b.Text == "Health for each body part");
        button.ButtonPressed = true;
        button.ButtonPressed = false;
        Check("The menu switches it off", !_player.BodyParts && Foe.Pace == 1f, $"pace {Foe.Pace}");
        _foe.TakeHit(10f, Foe.PointOn(BodyZone.Head), Vector3.Forward);
        Self.Suffer(20f, Wounds.Legs, true);
        Check("Then it is one bar", Dealt == 10f && Self.Health == 80f && Wounds.All.All(z => Foe.Wounds.Health(z) == 1f && Self.Wounds.Health(z) == 1f), $"{Dealt}, {Self.Health}");
        button.ButtonPressed = true;
        Check("And on again", _player.BodyParts, "");
    }

    // --- helpers

    private static bool Near01(float a, float b) => Mathf.Abs(a - b) < 0.001f;

    private void Look(float degrees) { _player.Camera.ResetPitch(); _player.Camera.AddPitch(Mathf.DegToRad(degrees)); Classes.AimPitch = _player.Camera.Pitch; }

    private async Task Face(Vector3 offset, float yaw = Mathf.Pi, DummyMode mode = DummyMode.Idle)
    {
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        Classes.StandDown();
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = Open;
        _player.Velocity = Vector3.Zero;
        _player.Motor.CancelAll();
        Look(0f);
        await Frames(1);
        Self.Restore();
        _scene.AddChild(_foe = new CombatDummy { Mode = mode, Position = Open + offset, Rotation = new Vector3(0f, yaw, 0f) });
        await Frames(10);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }
}
