using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Organs and small targets: which ones a shot or a blade gets to, what each does, what puts it right, and every switch and slider.
// Run: godot --headless --fixed-fps 60 --path . res://tests/organ_test.tscn
public partial class OrganTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private Combatant Foe => _foe.Combatant;

    public override async void _Ready()
    {
        Lines();
        States();
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        (_player.UseFamiliarity, _player.Motor.ClumsyMovement, _player.Enemies) = (false, false, false);
        Wounds.Roll = () => 0.999f;
        Usual();
        try { await Effects(); await Marks(); await Ends(); await Yours(); await Steps(); await Aiming(); await Downed(); await Blades(); await Speech(); await Sight(); await Kits(); await Armored(); await Blunt(); await Switches(); await Moment(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static void Usual()
    {
        (Organs.Rules, SmallTargets.Rules, Organs.Roll) = (new() { Scatter = 0f }, new() { Enemies = 0f }, () => 0.5f);
        LooseWeapon.Drops = new();
    }

    // --- without a scene

    private static string Names(IEnumerable<int> organs) => string.Join(", ", organs.Select(i => BodyPlan.Person.Zones[i].Name).Order());

    private void Lines()
    {
        Vector3 ahead = Vector3.Back, behind = Vector3.Forward, left = Vector3.Right;     // the way it flies: into the front, into the back, in from their left
        foreach (var (name, at, way, depth, organs) in new (string, Vector3, Vector3, float, string)[]
        {
            ("Heart from the front", new(-0.04f, 1.29f, -0.3f), ahead, 0.15f, "heart, left lung"),
            ("Right lung alone", new(0.1f, 1.33f, -0.3f), ahead, 1f, "right lung"),
            ("Liver", new(0.09f, 1.13f, -0.3f), ahead, 0.15f, "liver"),
            ("Stomach", new(-0.07f, 1.12f, -0.3f), ahead, 0.15f, "stomach"),
            ("Guts", new(0.04f, 0.96f, -0.3f), ahead, 0.15f, "guts"),
            ("Kidney from behind", new(-0.06f, 1.06f, 0.3f), behind, 0.08f, "left kidney"),
            ("The other kidney", new(0.06f, 1.06f, 0.3f), behind, 0.08f, "right kidney"),
            ("Spine from behind", new(0f, 1.2f, 0.3f), behind, 0.08f, "spine"),
            ("Both lungs from the side", new(-0.5f, 1.38f, 0.03f), left, 1f, "left lung, right lung"),
            ("Brain", new(0.03f, 1.67f, -0.3f), ahead, 1f, "brain"),
            ("Neck", new(0f, 1.51f, -0.3f), ahead, 0.08f, "neck"),
            ("A slash never gets to the heart", new(-0.03f, 1.29f, -0.3f), ahead, Depths.Slash, ""),
            ("A card in the belly stops short", new(0f, 1.05f, -0.3f), ahead, Depths.Card, ""),
            ("A fist has no depth", new(-0.03f, 1.29f, -0.3f), ahead, 0f, ""),
            ("Past the body", new(0.4f, 1.29f, -0.3f), ahead, 1f, ""),
        })
        {
            string got = Names(Organs.Along(BodyPlan.Person, at, way, depth).Select(o => o.Organ));
            Check(name, got == organs, $"{got}");
        }
        var plunge = Organs.Along(BodyPlan.Person, new(-0.04f, 1.45f, -0.115f), new Vector3(0f, -1f, 0.5f), 0.2f).Select(o => o.Organ);
        Check("Down into the chest is not straight through it", Names(plunge) != Names(Organs.Along(BodyPlan.Person, new(-0.04f, 1.45f, -0.115f), ahead, 0.2f).Select(o => o.Organ)), Names(plunge));
    }

    private void States()
    {
        Organs.Rules = new();
        Organs.Roll = () => 0.5f;
        Organs Shot(Vector3 at, float depth) { var o = new Organs(); o.Hit(at, Vector3.Back, depth, out _); return o; }
        Check("Well through it ruptures", Shot(new(0.09f, 1.13f, -0.3f), 1f).State("liver") == 2, "");
        var grazed = Shot(new(0.09f, 1.13f, -0.3f), 0.035f);
        int first = grazed.State("liver");
        grazed.Hit(new(0.09f, 1.13f, -0.3f), Vector3.Back, 0.035f, out _);
        Check("Barely in only damages, and the second time ruptures", first == 1 && grazed.State("liver") == 2, $"{first}, {grazed.State("liver")}");
        Organs.Rules.Rupture = 0f;
        Check("No chance to rupture: only damage", Shot(new(0.09f, 1.13f, -0.3f), 1f).State("liver") == 1, "");
        Organs.Rules.Rupture = 2f;
        Check("Twice the chance: always ruptures", Shot(new(0.09f, 1.13f, -0.3f), 0.035f).State("liver") == 2, "");
        (Organs.Rules.Rupture, Organs.Rules.Depth) = (1f, 0.5f);
        Check("Half as deep misses what a stab reached", Shot(new(-0.04f, 1.29f, -0.3f), 0.1f).State("heart") < 2, "");
        Organs.Rules = new();

        var lungs = new Organs();
        lungs.Set(lungs.Index("left lung"), 2);
        float one = lungs.StaminaCap;
        lungs.Set(lungs.Index("right lung"), 2);
        float two = lungs.StaminaCap;
        int gave = -1;
        float after = 0f;
        for (; gave < 0 && after < 60f; after += 0.1f) lungs.Tick(0.1f, 1f, out gave);
        Check("One lung leaves half the stamina, neither a fifth and half a minute", one == 0.5f && Mathf.Abs(two - 0.2f) < 0.001f && after is > 29f and < 31f, $"{one}, {two}, {after:0.0} s");
        Organs.Rules.Penalty = 0f;
        Check("Costs switched off", lungs.StaminaCap == 1f && lungs.Pace == 1f, $"{lungs.StaminaCap}");
        Organs.Rules = new();

        var liver = new Organs();
        liver.Set(liver.Index("liver"), 2);
        float lost = liver.Tick(1f, 1f, out _), twice = liver.Tick(1f, 2f, out _);
        liver.Dress(true);
        Check("A ruptured liver bleeds inside until dressed, and stays ruptured", lost > 0.02f && Mathf.IsEqualApprox(twice, lost * 2f) && liver.Tick(1f, 1f, out _) == 0f && liver.State("liver") == 2, $"{lost:0.000}, {twice:0.000}");
        liver.Mend(1000f);
        Check("A rupture doesn't mend by itself", liver.State("liver") == 2, "");
        liver.Dress(false);
        Check("A full kit repairs it", !liver.Hurt, "");
        liver.Set(liver.Index("guts"), 1);
        liver.Mend(Organs.MendTime + 1f);
        Check("Damage mends", !liver.Hurt, "");
    }

    // --- one body

    private HitInfo Shot(Vector3 at, Vector3 way, float depth, float damage = 5f, AimSpot? spot = AimSpot.Middle)
        => new() { Source = Self, Damage = damage, Direction = (way with { Y = 0f }).Normalized(), Path = way.Normalized(), At = at, Depth = depth, Spot = spot, Ranged = true };

    // Into the front of them, at this place on a body that faces -Z
    private void Pierce(float x, float y, float depth = 1f, float damage = 5f) => Foe.Take(Shot(_foe.GlobalTransform * new Vector3(x, y, -0.3f), _foe.GlobalBasis.Z, depth, damage));

    private async Task Effects()
    {
        await Face(3f);
        Pierce(0.09f, 1.13f);
        Check("A shot to the liver folds them", Foe.Organs.State("liver") == 2 && Foe.Stunned > 0.8f && Foe.Doubled > 0f && Foe.Bleeding, $"stunned {Foe.Stunned:0.0}, {Foe.Summary()}");
        Check("And says so", Foe.Ailment.StartsWith("Liver"), Foe.Ailment);
        float health = Foe.Health;
        await Frames(120);
        Check("They lose blood inside", Foe.Health < health - 3f, $"{health:0.0} to {Foe.Health:0.0}");

        await Face(3f);
        Pierce(-0.04f, 1.29f, 0.15f);
        bool stood = Foe.IsAlive;
        bool fell = await Until(() => !Foe.IsAlive, 420);
        Check("Through the heart: up for a moment, then down for good", stood && fell, $"{stood}, {Foe.Health:0}");

        await Face(3f);
        int deaths = 0;
        Foe.Died += () => deaths++;
        Foe.Take(Shot(Foe.PointOn(BodyZone.Head), _foe.GlobalBasis.Z, 1f));
        await Frames(5);
        Check("Through the brain: down at once, and only once", !Foe.IsAlive && deaths == 1, $"{Foe.Health:0}, died {deaths} times");

        await Face(3f);
        Pierce(0.1f, 1.33f);
        await Frames(2);
        Check("A lung takes half the stamina", Foe.FullStamina == Foe.MostStamina * 0.5f && Foe.Stamina <= Foe.FullStamina, $"{Foe.Stamina:0} of {Foe.FullStamina:0}");

        await Face(3f);
        Foe.Take(Shot(_foe.GlobalTransform * new Vector3(0f, 1.2f, 0.3f), -_foe.GlobalBasis.Z, 0.15f));
        Check("Through the spine from behind: the legs go", Foe.Organs.State("spine") == 2 && Foe.Crawling, Foe.Summary());

        await Face(3f);
        Foe.Tough = true;
        Foe.Take(Shot(Foe.PointOn(BodyZone.Head), _foe.GlobalBasis.Z, 1f));
        Check("Someone tough stands it once", Foe.IsAlive, $"{Foe.Health:0}");

        await Face(3f);
        Foe.Shield = 50f;
        Pierce(-0.04f, 1.29f);
        Check("Magic that soaks it up keeps it out", !Foe.Organs.Hurt, Foe.Summary());
        Foe.Shield = 0f;
        Foe.Guarding = true;
        Pierce(-0.04f, 1.29f);
        Check("So does a guard", !Foe.Organs.Hurt, Foe.Summary());
        Foe.Guarding = false;
        Foe.Take(new HitInfo { Source = Self, Damage = 10f, Direction = _foe.GlobalBasis.Z, At = Foe.PointOn(BodyZone.Torso) });
        Check("A blunt blow reaches none", !Foe.Organs.Hurt, Foe.Summary());
        Foe.Restore();
        Pierce(0.09f, 1.13f);
        Foe.Restore();
        Check("Restored, they are whole again", !Foe.Organs.Hurt && Foe.Summary() == "", Foe.Summary());
    }

    // The marks sit on the model, whatever it is doing
    private async Task Marks()
    {
        foreach (string name in new[] { "standing", "attacking" })
        {
            await Face(3f, name == "attacking" ? DummyMode.Knife : DummyMode.Idle);
            if (name == "attacking") { _foe.Striker.Begin(new Strike(1.5f, 1.5f, 1f, 0.4f, 0.4f)); await Frames(20); }
            var sk = (Skeleton3D)_foe.FindChildren("*", "Skeleton3D", true, false)[0];
            Vector3 Bone(string end) => sk.GlobalTransform * sk.GetBoneGlobalPose(Enumerable.Range(0, sk.GetBoneCount()).First(i => sk.GetBoneName(i).EndsWith(end))).Origin;
            foreach (var (part, bone, far) in new[] { (Small.LeftHand, "LeftHand", 0.12f), (Small.RightHand, "RightHand", 0.12f), (Small.LeftFoot, "LeftFoot", 0.12f), (Small.RightFoot, "RightFoot", 0.12f), (Small.LeftEye, "Head", 0.22f), (Small.RightEye, "Head", 0.22f), (Small.Jaw, "Head", 0.18f) })
                Check($"The {SmallTargets.Name(part)} of someone {name}", Foe.PointOn(part).DistanceTo(Bone(bone)) < far, $"{_foe.ToLocal(Foe.PointOn(part)):0.00}, the bone at {_foe.ToLocal(Bone(bone)):0.00}");
            Vector3 eyes = _foe.ToLocal(Foe.PointOn(Small.LeftEye)), jaw = _foe.ToLocal(Foe.PointOn(Small.Jaw));
            if (name == "standing") Check("Eyes over jaw, both in front, left on the left", eyes.Y > jaw.Y + 0.05f && eyes.Z < -0.04f && jaw.Z < -0.04f && eyes.X < _foe.ToLocal(Foe.PointOn(Small.RightEye)).X, $"{eyes:0.00}, {jaw:0.00}");
        }
    }

    // Small targets, by a shot straight at each one
    private async Task Ends()
    {
        async Task Hit(Small part, float damage, float depth = 0f, float off = 0f)
        {
            Vector3 way = _foe.GlobalBasis.Z, at = Foe.PointOn(part) + _foe.GlobalBasis.X * off;
            Foe.Take(Shot(at - way * 0.2f, way, depth, damage, null));
            await Frames(1);
        }
        foreach (var part in Enum.GetValues<Small>())
        {
            await Face(3f);
            await Hit(part, 3f);
            bool light = Foe.Parts.Out(part) && !Foe.Parts.Gone(part), hand = part is Small.LeftHand or Small.RightHand;
            Check($"A light hit on the {SmallTargets.Name(part)}", light != hand && Foe.LastHit == SmallTargets.ZoneOf(part), $"{Foe.LastHit}, {Foe.Parts.Left(part):0.0} s");
            Foe.Restore();
            await Hit(part, 16f);
            Check($"A hard one", Foe.Parts.Gone(part), Foe.Summary());
        }
        await Face(3f);
        await Hit(Small.LeftFoot, 16f);
        bool one = !Foe.Crawling && Foe.Wounds.LegsHurt == 1;
        await Hit(Small.RightFoot, 16f);
        Check("One foot limps, both crawl", one && Foe.Crawling, $"{Foe.Wounds.LegsHurt}");

        await Face(3f);
        await Hit(Small.LeftHand, 16f);
        Check("A crippled hand is a hurt arm", Foe.Wounds.ArmsHurt == 1 && !Foe.Organs.Hurt, $"{Foe.Wounds.ArmsHurt}");
        await Face(3f);
        await Hit(Small.RightEye, 3f, 1f);
        Check("Through the eye is through the brain", !Foe.IsAlive, $"{Foe.Health:0}");
        await Face(3f);
        await Hit(Small.Jaw, 3f, 0f, 0.13f);
        Check("Beside it is not on it", !Foe.Parts.Hurt, Foe.Summary());

        // Weapons
        await Face(3f, DummyMode.Knife);
        _foe.Mode = DummyMode.Idle;
        Foe.Take(Shot(Foe.WeaponPoint - _foe.GlobalBasis.Z * 0.2f, _foe.GlobalBasis.Z, 1f, 3f, AimSpot.Weapon));
        bool kept = Foe.Armed && Foe.Exposed > 0.5f && !Foe.Organs.Hurt;
        Foe.Take(Shot(Foe.WeaponPoint - _foe.GlobalBasis.Z * 0.2f, _foe.GlobalBasis.Z, 1f, 16f, AimSpot.Weapon));
        Check("A light hit on the weapon opens them up, a hard one takes it", kept && !Foe.Armed && Prop.All.OfType<LooseWeapon>().Any(), $"kept {kept}, armed {Foe.Armed}");
        foreach (var loose in Prop.All.OfType<LooseWeapon>().ToArray()) loose.QueueFree();
        await Face(3f, DummyMode.Knife);
        _foe.Mode = DummyMode.Idle;
        await Hit(Small.RightHand, 16f);
        Check("A crippled hand drops it and can't take another", !Foe.Armed && Foe.Dropped is { } mine && !mine.Suits(Foe), $"armed {Foe.Armed}, {Foe.Dropped}, {Foe.Summary()}");
        foreach (var loose in Prop.All.OfType<LooseWeapon>().ToArray()) loose.QueueFree();
        Foe.Mend(SmallTargets.MendTime + 1f);
        Check("Hands heal in time", !Foe.Parts.Hurt, Foe.Summary());
    }

    private async Task Yours()
    {
        await Face(3f);
        var foe = Foe;
        void Into(Vector3 at) => Self.Take(Shot(_player.GlobalTransform * at, _player.GlobalBasis.Z, 1f) with { Source = foe });
        Into(new(0.03f, 1.67f, -0.3f));
        Check("Fatal hits only leave you gravely wounded", Self.IsAlive && Self.GravelyWounded && Self.Health <= Self.MaxHealth * 0.11f && Self.Floored > 1f, $"{Self.Health:0}, {Self.Floored:0.0}");
        Self.Restore();
        Into(new(0.09f, 1.13f, -0.3f));
        for (int i = 0; i < 90 * 60; i++) Self.Tick(1f / 60f);
        Check("Nor does bleeding inside finish you", Self.IsAlive && Self.Health < Self.MaxHealth * 0.12f, $"{Self.Health:0.0}");
        Self.Restore();
        Organs.Rules.PlayerBleed = 0f;
        Into(new(0.09f, 1.13f, -0.3f));
        for (int i = 0; i < 1800; i++) Self.Tick(1f / 60f);
        Check("Your bleeding switched off", Self.Health > Self.MaxHealth * 0.6f, $"{Self.Health:0.0}");
        Usual();
        Self.Restore();
        Organs.Rules.Lethal = true;
        Into(new(0.03f, 1.67f, -0.3f));
        Check("Unless they may kill you", !Self.IsAlive, $"{Self.Health:0}");
        Usual();
        await Frames(2);
        await Until(() => Self.IsAlive, 900);
        await Face(3f);
        Self.Parts.Hit(Small.LeftEye, true);
        await Frames(40);
        var veil = _player.GetChildren().OfType<OrganMoment>().First();
        Check("The side of a blind eye goes dark", veil.Shut is { X: > 0.9f, Y: < 0.1f }, $"{veil.Shut}");
        Self.Restore();
        await Frames(40);
        Check("And light again", veil.Shut == Vector2.Zero, $"{veil.Shut}");
    }

    // The right stick, a step at a time. They face us, so their left is on our right
    private async Task Steps()
    {
        _player.UseClass("Monk");
        await Face(1.1f);
        await Push("look_down");
        Check("With nothing sharp there is no stop at the belly", Classes.AimName == "left leg", Classes.AimName);
        _player.UseClass("Rogue");
        await Face(1.1f, DummyMode.Knife);
        _foe.Mode = DummyMode.Idle;
        foreach (var (way, name) in new[] { ("look_up", "head"), ("look_up", "eyes"), ("look_down", "head"), ("look_down", "jaw"), ("look_up", "head"), ("look_down", "jaw"), ("look_down", "chest"), ("look_down", "belly"), ("look_up", "chest"),
            ("look_down", "belly"), ("look_down", "left leg"), ("look_down", "left foot"), ("look_left", "right foot"), ("look_up", "right leg"), ("look_up", "belly"), ("look_up", "chest"),
            ("look_left", "right arm"), ("look_left", "right hand"), ("look_left", "weapon"), ("look_right", "right hand"), ("look_right", "right arm"), ("look_right", "chest"), ("look_right", "left arm"), ("look_right", "left hand"), ("look_right", "left hand") })
        {
            await Push(way);
            Check($"{way[5..]}: {name}", Classes.AimName == name, Classes.AimName);
        }
        (Organs.Rules.Enemies, SmallTargets.Rules) = (false, new() { Disarm = false, Blinding = false, Silence = false, Cripple = false });
        await Face(1.1f);
        var was = new List<string>();
        foreach (string way in new[] { "look_up", "look_up", "look_down", "look_down", "look_down", "look_up", "look_right", "look_right" }) { await Push(way); was.Add($"{Classes.Called}"); }
        Check("With all of it off, the old six", string.Join(" ", was) == "Head Head Torso LeftLeg LeftLeg Torso LeftArm LeftArm", string.Join(" ", was));
        Usual();
    }

    private async Task Aiming()
    {
        _player.UseClass("Ranger");
        foreach (var (ways, organs) in new[] { (Array.Empty<string>(), "heart spine"), (["look_down", "look_up", "look_down"], "guts spine") })
        {
            await Face(6f);
            foreach (string way in ways) await Push(way);
            Vector3 from = Classes.Chest, at = Classes.AimPoint(from);
            Foe.Take(Shot(at, at - from, 1f, 1f));
            Check($"A locked shot at the {Classes.AimName}", organs.Split(' ').All(o => Foe.Organs.State(o) > 0), Foe.Summary());
        }
        await Face(6f);
        Organs.Rules.Scatter = 1f;
        var spots = new List<Vector3>();
        for (int i = 0; i < 60; i++) { await Frames(4); spots.Add(_foe.ToLocal(Classes.AimPoint(Classes.Chest))); }
        float wide = spots.Max(s => s.X) - spots.Min(s => s.X);
        Check("A locked aim wanders over the chest", wide is > 0.08f and < 0.3f && spots.All(s => Wounds.At(s) == BodyZone.Torso), $"{wide:0.00} m");
        Usual();

        // Nobody locked: exactly where the screen points
        await Face(6f);
        await Tap("shared_lock");
        await Frames(5);
        if (Classes.Target != null || !Classes.InCombat) { Classes.StandDown(); Classes.Engage(null); }
        var camera = _player.Camera.Camera;
        Vector3 there = _foe.GlobalTransform * new Vector3(0.09f, 1.13f, 0f);
        for (int i = 0; i < 40; i++)
        {
            Vector3 to = there - camera.GlobalPosition, look = -camera.GlobalBasis.Z;
            _player.RotateY(Mathf.Wrap(Mathf.Atan2(-to.X, -to.Z) - Mathf.Atan2(-look.X, -look.Z), -Mathf.Pi, Mathf.Pi));
            _player.Camera.AddPitch(Mathf.Asin(to.Normalized().Y) - Mathf.Asin(look.Y));
            await Frames(1);
        }
        Vector3 aimed = Classes.AimPoint(Classes.Chest);
        Check("Unlocked, a shot goes where the crosshair is", Classes.Target == null && aimed.DistanceTo(there) < 0.06f, $"{_foe.ToLocal(aimed):0.00}, target {Classes.Target}");
    }

    // Shots at someone on the floor, from every side
    private async Task Downed()
    {
        _player.Camera.AimSway = false;
        foreach (string by in new[] { "Gunslinger", "Ranger" })
        {
            _player.UseClass(by);
            foreach (bool front in new[] { false, true })
                foreach (int turn in new[] { 0, 90, 180, 270 })
                {
                    await Face(5f);
                    Organs.Rules.Enemies = turn is 0 or 90;      // the aim is reckoned another way without them
                    _foe.RotationDegrees = Vector3.Up * turn;
                    (Foe.Floored, Foe.Stunned, Foe.FaceDown) = (4f, 4f, front);
                    await Frames(40);
                    float before = Foe.Health;
                    bool locked = Classes.Target == Foe;       // the heart is in there, so it may end them
                    if (by == "Gunslinger") { await Tap("gunslinger_shoot"); await Frames(30); }
                    else
                    {
                        Vector3 from = Classes.Chest;
                        Projectile.Fire(new Projectile { Source = Self, Velocity = (Classes.AimPoint(from) - from).Normalized() * 40f, Hit = new HitInfo { Damage = 10f } }, from, null);
                        await Frames(30);
                    }
                    Check($"{(by == "Ranger" ? "An arrow" : "A bullet")} finds a foe on their {(front ? "front" : "back")}, turned {turn}", locked && Foe.Health < before && Foe.LastHit is BodyZone.Torso or BodyZone.LeftArm or BodyZone.RightArm, $"{before - Foe.Health}, {Foe.LastHit}");
                }
        }
        // Nothing stands where they stood
        var ray = PhysicsRayQueryParameters3D.Create(_foe.GlobalPosition + new Vector3(-2f, 1.2f, 0f), _foe.GlobalPosition + new Vector3(2f, 1.2f, 0f), Combatant.FighterLayer);
        bool gone = _foe.GetWorld3D().DirectSpaceState.IntersectRay(ray).Count == 0;
        await Until(() => Foe.Floored <= 0f, 400);
        await Frames(3);
        Check("Nothing is in the air above them, until they get up", gone && _foe.GetWorld3D().DirectSpaceState.IntersectRay(ray).Count > 0, $"clear {gone}");
        _player.Camera.AimSway = true;
        Usual();
    }

    private async Task Blades()
    {
        _player.UseClass("Rogue");
        await Face(1.1f);
        Foe.Take(new HitInfo { Source = Self, Damage = 5f, Direction = Vector3.Forward });
        Foe.Restore();
        // From behind, at the belly
        _foe.Rotation = Vector3.Zero;
        await Frames(3);
        for (int i = 0; i < 1; i++) await Push("look_down");
        Classes.Striker.Begin(new Strike(1.6f, 3f, 5f, 0.02f, 0.1f) { Blade = true, Depth = Depths.Stab });
        await Until(() => Foe.Health < Foe.MaxHealth, 40);
        string stabbed = Foe.Summary();
        Check("A stab in the back reaches the spine or a kidney", Foe.Organs.State("spine") > 0 || Foe.Organs.State("left kidney") > 0 || Foe.Organs.State("right kidney") > 0, $"{Foe.Health} {Classes.AimName}: {stabbed}");
        await Face(1.1f);
        for (int i = 0; i < 6; i++) { Classes.Striker.Begin(new Strike(1.6f, 3f, 2f, 0.02f, 0.02f) { Blade = true }); await Frames(25); }
        Check("Slashes never reach the heart", Foe.Organs.State("heart") == 0 && Foe.Health < Foe.MaxHealth, Foe.Summary());

        _player.UseClass("Fighter");
        await Face(1.3f);
        if (!Classes.Sword.Drawn) Classes.ToggleSword();
        await Frames(5);
        await Push("look_up"); await Push("look_down"); await Push("look_down");
        await Tap(ClassController.SwingAction);
        await Until(() => Foe.Health < Foe.MaxHealth, 60);
        Check("A sword's thrust goes deep", Foe.Organs.Hurt, $"{Classes.AimName}: {Foe.Summary()}");
        if (Classes.SwordOut) Classes.ToggleSword();
    }

    private async Task Speech()
    {
        _player.UseClass("Wizard");
        await Face(5f);
        var wizard = (WizardKit)Classes.Kit;
        async Task Glyph(string what) { await Tap(what); await Frames(25); }
        await Glyph("wizard_air");
        Self.Parts.Hit(Small.Jaw, true);
        float mana = wizard.Mana;
        await Tap("wizard_cast");
        await Frames(5);
        Check("A broken jaw stops a new spell", wizard.Written.Count == 1 && wizard.Mana >= mana, $"{wizard.Written.Count} written, {Classes.Notice}");
        Input.ActionPress("wizard_store"); await Frames(3); await Tap("wizard_fire"); await Frames(5); Free();
        Check("And preparing one", wizard.Prepared == 0, $"{wizard.Prepared}");
        Self.Parts.Reset();
        Input.ActionPress("wizard_store"); await Frames(3); await Tap("wizard_fire"); await Frames(5); Free();
        bool ready = wizard.Prepared == 1;
        Self.Parts.Hit(Small.Jaw, true);
        await Frames(20);
        await Tap("wizard_cast");
        await Frames(3);
        Check("One prepared before still works", ready && wizard.Prepared == 0, $"{ready}, {wizard.Prepared}");
        Self.Restore();
        _player.UseClass("Sorcerer");
        await Face(5f);
        Self.Parts.Hit(Small.Jaw, true);
        await Tap("sorcerer_bolt");
        Check("A Sorcerer needs no words", await Until(() => Foe.Health < Foe.MaxHealth, 90), $"{Foe.Health:0}");
        Self.Restore();
    }

    private async Task Sight()
    {
        Classes.StandDown();
        _foe.QueueFree();
        _player.GlobalPosition = Open;
        var foe = _player.AddFoe("Boxer", Open + Vector3.Forward * 8f, new EnemySquad(new EnemyTuning()), Mathf.Pi);
        bool saw = await Until(() => foe.Brain.Foe == Self, 300);
        Check("With both eyes it finds you", saw, $"{foe.Brain.Doing}");
        foe.QueueFree();
        await Frames(3);
        foe = _player.AddFoe("Boxer", Open + Vector3.Forward * 8f, new EnemySquad(new EnemyTuning()), Mathf.Pi);
        foe.Combatant.Parts.Hit(Small.LeftEye, true);
        foe.Combatant.Parts.Hit(Small.RightEye, true);
        await Frames(300);
        Check("With neither it doesn't", foe.Combatant.Sight == 0f && foe.Brain.Foe == null, $"{foe.Brain.Doing}");
        foe.QueueFree();
        await Frames(3);
    }

    private async Task Kits()
    {
        await Face(6f);
        void Harm()
        {
            Self.Restore();
            Self.Organs.Set(Self.Organs.Index("liver"), 2);
            foreach (var part in Enum.GetValues<Small>()) Self.Parts.Hit(part, true);
        }
        Harm();
        Self.Dress(true);
        Check("A splint in a dungeon: no more bleeding, hands and jaw held, the eyes and the liver no better", !Self.Bleeding && Self.Organs.State("liver") == 2 && !Self.Parts.Gone(Small.Jaw) && !Self.Parts.HandGone && Self.Parts.BlindEyes == 2, Self.Summary());
        Harm();
        Self.Dress(false);
        Check("A full kit: all of it", Self.Summary() == "", Self.Summary());
        Self.Parts.Hit(Small.Jaw, true);
        Self.Heal(999f);
        Check("A kit is worth using on a jaw alone", _player.Kits.WhyNot() != "Not hurt", _player.Kits.WhyNot());
        Self.Restore();
        Check("But not on nothing", _player.Kits.WhyNot() == "Not hurt", _player.Kits.WhyNot());
    }

    private static Armor[] In(params string[] ids) => Armor.All.Where(a => ids.Contains(a.Id)).ToArray();

    private async Task Armored()
    {
        var ways = new (string, string[], float X, float Y, float Depth, bool Edge, bool Hurt)[]
        {
            ("An arrow stops at plate", ["plate_suit"], -0.04f, 1.29f, Depths.Arrow, false, false),
            ("It goes through leather", ["leather_suit"], -0.04f, 1.29f, Depths.Arrow, false, true),
            ("A spear goes through plate", ["plate_suit"], -0.04f, 1.29f, 0.4f, false, true),
            ("So does a bullet", ["plate_suit"], -0.04f, 1.29f, Depths.Bullet, false, true),
            ("A halberd's cut stops at plate", ["plate_suit"], 0.06f, 1.13f, 0.09f, true, false),
            ("And reaches the liver through leather", ["leather_suit"], 0.06f, 1.13f, 0.09f, true, true),
            ("The neck is open between the two", ["plate_suit", "plate_helmet"], 0f, 1.51f, Depths.Stab, false, true),
        };
        foreach (var (name, worn, x, y, depth, edge, hurt) in ways)
        {
            await Face(3f);
            Foe.Worn = In(worn);
            Vector3 nod = y < 1.47f ? Vector3.Zero : _foe.ToLocal((Foe.PointOn(Small.LeftEye) + Foe.PointOn(Small.RightEye)) * 0.5f) - new Vector3(0f, 1.665f, -0.095f);     // the neck goes with the head
            Foe.Take(Shot(_foe.GlobalTransform * (new Vector3(x, y, -0.3f) + nod), _foe.GlobalBasis.Z, depth) with { Cuts = true, Along = edge ? Vector3.Right : null });
            Check(name, Foe.Organs.Hurt == hurt && Foe.Health < Foe.MaxHealth && (hurt || !Foe.Bleeding), $"{Foe.Health:0}, {Foe.Summary()}");
        }
        foreach (var (name, worn, x, y, edge, bleeds) in new (string, string[], float, float, bool, bool)[]
        {
            ("A stab under the arm finds the gap in plate", ["plate_suit"], 0.2f, 1.36f, false, true), ("A cut there doesn't", ["plate_suit"], 0.2f, 1.36f, true, false),
            ("A stab goes through the slit of a closed helmet", ["plate_helmet"], 0.03f, 1.665f, false, true), ("Above the slit it stops", ["plate_helmet"], 0.03f, 1.75f, false, false),
            ("An open helmet has no slit to find", ["open_helmet"], 0.03f, 1.75f, false, false),
        })
        {
            await Face(3f);
            Foe.Worn = In(worn);
            Vector3 nod = y < 1.47f ? Vector3.Zero : _foe.ToLocal((Foe.PointOn(Small.LeftEye) + Foe.PointOn(Small.RightEye)) * 0.5f) - new Vector3(0f, 1.665f, -0.095f);
            Foe.Take(Shot(_foe.GlobalTransform * (new Vector3(x, y, -0.3f) + nod), _foe.GlobalBasis.Z, edge ? 0.04f : 0.1f) with { Cuts = true, Along = edge ? Vector3.Right : null });
            Check(name, Foe.Blow is { } got && got.Cuts == bleeds && got.Depth > 0f == bleeds, $"{Foe.Health:0}, {Foe.Blow?.Depth}, {Foe.Summary()}");
        }
        Foe.Worn = In("plate_helmet");
        float visor = Foe.Visor;
        Foe.Worn = In("open_helmet");
        Check("A closed helmet leaves six tenths of what its wearer notices, an open one all", visor == 0.6f && Foe.Visor == 1f && EnemyTuning.Notices(45f, 8f) && !EnemyTuning.Notices(45f, 8f, visor) && EnemyTuning.Notices(170f, 3f) && !EnemyTuning.Notices(170f, 3f, visor) && EnemyTuning.Notices(20f, 8f, visor), $"{visor}, {Foe.Visor}");
        Foe.Worn = [];
        foreach (var (id, edge, point, crush) in new[] { ("sword", 0.04f, 0.3f, 0f), ("spear", 0.03f, 0.4f, 0f), ("axe", 0.08f, 0f, 1f), ("mace", 0f, 0f, 1.3f), ("warhammer", 0f, 0f, 1.7f), ("staff", 0f, 0f, 1f) })
        {
            var kind = SteeredWeapon.Named(id);
            Check($"How deep a {id} goes", kind.Edge == edge && kind.Point == point && (crush == 0f || kind.Crush == crush), $"{kind.Edge}, {kind.Point}, {kind.Crush}");
        }
        // Swung for real
        foreach (var (id, worn, bleeds) in new[] { ("sword", "", true), ("sword", "plate_suit", false), ("mace", "", false) })
        {
            _player.UseClass("Fighter");
            _player.CarrySteered(id);
            await Face(1.3f);
            Foe.Worn = In(worn);
            if (!Classes.Sword.Drawn) Classes.ToggleSword();
            await Frames(20);
            HitInfo felt = null;
            Foe.Struck += (hit, _, _) => felt ??= hit;
            await Push("look_up"); await Push("look_right");
            await Tap(ClassController.SwingAction);
            await Until(() => felt != null, 90);
            Check($"A {id} on {(worn == "" ? "bare skin" : "plate")} {(bleeds ? "cuts" : "draws no blood")}", felt != null && felt.Cuts == bleeds && felt.Depth > 0f == bleeds && (id == "mace") == felt.Crush > 1f, $"{felt?.Cuts}, {felt?.Depth}, {felt?.Crush}");
            if (Classes.SwordOut) Classes.ToggleSword();
        }
    }

    private HitInfo Thump(float x, float y, float damage, float crush = 1f)
        => new() { Source = Self, Damage = damage, Crush = crush, Direction = _foe.GlobalBasis.Z, At = _foe.GlobalTransform * new Vector3(x, y, -0.11f) };

    private async Task Blunt()
    {
        async Task<(float Health, float Stamina)> Felt(HitInfo hit) { float h = Foe.Health, s = Foe.Stamina; Foe.Take(hit); await Task.CompletedTask; return (h - Foe.Health, s - Foe.Stamina); }
        foreach (var (name, damage, crush, health, stamina) in new[] { ("front kick", 8f, 1f, 4f, 9.6f), ("back kick", 20f, 1f, 10f, 24f), ("mace", 18f, 1.3f, 9f, 28.08f), ("warhammer", 18f, 1.7f, 9f, 36.72f) })
        {
            await Face(3f);
            var (h, s) = await Felt(Thump(0f, 1.13f, damage, crush));
            Check($"A {name} takes breath first", Mathf.Abs(h - health) < 0.6f && Mathf.Abs(s - stamina) < 0.6f && Foe.Breathless > 2f, $"{h} health, {s} stamina, breathless {Foe.Breathless:0.0}");
        }
        await Face(3f);
        Foe.Stamina = 0f;
        var (spent, _) = await Felt(Thump(0f, 1.13f, 18f));
        Check("With no breath left it is all health", spent == 18f, $"{spent}");

        await Face(3f);
        Foe.Take(Thump(0.06f, 1.13f, 10f));
        bool bruised = Foe.Organs.State("liver") == 1 && !Foe.Bleeding && Foe.Stunned > 0.7f && Foe.Summary().Contains("Liver bruised");
        string first = Foe.Summary();
        Foe.Take(Thump(0.06f, 1.13f, 12f));
        bool still = Foe.Organs.State("liver") == 1;
        Foe.Take(Thump(0.06f, 1.13f, 18f));
        Check("A blow to the liver bruises it, and only a hard one after that ruptures it", bruised && still && Foe.Organs.State("liver") == 2 && Foe.Bleeding, $"{first}; {still}; {Foe.Summary()}");
        await Face(3f);
        Foe.Take(Thump(0.06f, 1.13f, 9f));
        Check("A light one bruises nothing", !Foe.Organs.Hurt, Foe.Summary());

        await Face(3f);
        Foe.Take(Thump(0.08f, 1.3f, 18f));
        bool cracked = Foe.Organs.CrackedRib && Foe.FullStamina == Foe.MostStamina * 0.8f && Foe.Organs.State("right lung") == 0;
        Organs.Roll = () => 0.1f;
        Foe.Take(Thump(0.08f, 1.3f, 18f));
        bool into = Foe.Organs.State("right lung") == 2;
        Foe.Dress(true);
        bool kept = Foe.Organs.CrackedRib;
        Foe.Dress(false);
        Check("A hard one to the chest cracks a rib, the next may put it in a lung, and a kit sees to it", cracked && into && kept && !Foe.Organs.CrackedRib, $"{cracked}, {into}, {kept}");
        Usual();

        await Face(3f);
        var (head, _) = await Felt(Thump(0f, 1.69f, 15f) with { At = null, On = [BodyZone.Head] });
        Check("A hard one to the head dazes, and takes its full health", Foe.Dazed > 3f && Foe.Asleep <= 0f && Foe.Trembles < 0.6f && Foe.HurtPace < 0.9f && head >= 15f, $"{Foe.Dazed:0.0}, {head}");
        await Frames(250);
        Check("It passes", Foe.Dazed <= 0f, $"{Foe.Dazed:0.0}");
        await Face(3f);
        Foe.Take(Thump(0f, 1.69f, 24f) with { At = null, On = [BodyZone.Head] });
        Check("A harder one puts them out", Foe.Asleep > 2.5f, $"{Foe.Asleep:0.0}");
        await Face(3f);
        Foe.Worn = In("plate_helmet");
        Foe.Take(Thump(0f, 1.69f, 20f) with { At = null, On = [BodyZone.Head] });
        Check("A helmet takes the edge off that", Foe.Dazed <= 0f && Foe.Asleep <= 0f, $"{Foe.Dazed:0.0}");
        await Face(3f);
        Foe.Worn = In("plate_suit");
        Foe.Take(Thump(0.08f, 1.3f, 18f, 1.7f));
        Check("A warhammer cracks a rib through plate", Foe.Organs.CrackedRib, Foe.Summary());

        // A boxer's left to the body
        _player.UseClass("Boxer");
        await Face(1.1f);
        Foe.Take(new HitInfo { Source = Self, Damage = 10f, Crush = 1f, Drain = 30f, Boxing = true, BodyShot = true, LeftHand = true, Direction = _foe.GlobalBasis.Z });
        Check("A boxer's left hook to the body finds the liver", Foe.Organs.State("liver") == 1 && Foe.MaxHealth - Foe.Health == 10f && Mathf.Abs(Foe.Stamina - (Foe.MostStamina - 30f)) < 0.5f, $"{Foe.Health:0}, {Foe.Stamina:0}, {Foe.Summary()}");

        Organs.Rules.Blunt = false;
        await Face(3f);
        var (old, none) = await Felt(Thump(0.06f, 1.13f, 18f));
        Check("Switched off, it is only damage", old == 18f && none == 0f && !Foe.Organs.Hurt, $"{old}, {none}");
        Usual();

        _player.Enemies = true;
        await Frames(10);
        foreach (var mode in new[] { DummyMode.Leather, DummyMode.Plate, DummyMode.PlateSword })
            Check($"One stands in the yard: {DemoPlayer.DummyNames[mode]}", _player.Dummies.Count(d => d.Mode == mode && d.Combatant.Worn.Length == 2 && d.IsOnFloor() && d.GlobalPosition.Y < 0.2f) == 1, "");
        _player.Enemies = false;
    }

    private async Task Switches()
    {
        await Face(3f);
        Organs.Rules.Enemies = false;
        Pierce(-0.04f, 1.29f);
        Self.Take(Shot(_player.GlobalTransform * new Vector3(0.09f, 1.13f, -0.3f), _player.GlobalBasis.Z, 1f) with { Source = Foe });
        Check("Only you have organs", !Foe.Organs.Hurt && Self.Organs.Hurt, $"{Foe.Summary()}; {Self.Summary()}");
        Usual();
        Self.Restore(); Foe.Restore();
        Organs.Rules.Player = false;
        Pierce(-0.04f, 1.29f);
        Self.Take(Shot(_player.GlobalTransform * new Vector3(0.09f, 1.13f, -0.3f), _player.GlobalBasis.Z, 1f) with { Source = Foe });
        Check("Only enemies do", Foe.Organs.Hurt && !Self.Organs.Hurt, $"{Foe.Summary()}; {Self.Summary()}");
        Usual();
        foreach (var (name, part, off) in new (string, Small, Action)[] { ("eyes", Small.LeftEye, () => SmallTargets.Rules.Blinding = false), ("jaw", Small.Jaw, () => SmallTargets.Rules.Silence = false), ("feet", Small.LeftFoot, () => SmallTargets.Rules.Cripple = false) })
        {
            Foe.Restore(); Self.Restore();
            off();
            Foe.Parts.Hit(part, true);
            bool none = !Foe.Parts.Hurt;
            Foe.Parts.Hit(part == Small.Jaw ? Small.LeftFoot : Small.Jaw, true);
            Check($"No {name}, and the others still count", none && Foe.Parts.Hurt, Foe.Summary());
            Usual();
        }
        SmallTargets.Rules.Time = 2f;
        Foe.Restore();
        Foe.Parts.Hit(Small.LeftEye, false);
        Check("Blinded twice as long", Foe.Parts.Left(Small.LeftEye) == SmallTargets.BloodTime * 2f, $"{Foe.Parts.Left(Small.LeftEye)}");
        Usual();
        SmallTargets.Rules.Enemies = 1f;
        Check("Enemies always go for a small one", Enumerable.Range(0, 20).All(_ => SmallTargets.Pick() != null), "");
        SmallTargets.Rules.Enemies = 0f;
        Check("Or never", SmallTargets.Pick() == null, "");

        // All off: the same shot costs what it did before there were any
        (Organs.Rules.Enemies, SmallTargets.Rules) = (false, new() { Disarm = false, Blinding = false, Silence = false, Cripple = false });
        Foe.Restore();
        Pierce(-0.04f, 1.29f, 1f, 10f);
        Check("All off: only the wound", Foe.Health == Foe.MaxHealth - 10f && Foe.Wounds.Health(BodyZone.Torso) == 0.9f && Foe.Stunned < 0.01f && !Foe.Bleeding, $"{Foe.Health}, {Foe.Summary()}");
        Check("And one middle to the torso", Foe.MarkOn(BodyZone.Torso, AimSpot.Middle, default) == Foe.PointOn(BodyZone.Torso), "");
        Usual();
    }

    private async Task Moment()
    {
        var moment = _player.GetChildren().OfType<OrganMoment>().First();
        await Face(3f);
        Foe.Take(Shot(Foe.PointOn(BodyZone.Head), _foe.GlobalBasis.Z, 1f));
        await Frames(3);
        bool quiet = !moment.IsShowing;
        await Face(3f);
        Organs.Rules.KillMoment = true;
        Foe.Take(Shot(Foe.PointOn(BodyZone.Head), _foe.GlobalBasis.Z, 1f));
        await Frames(12);
        Check("A slow moment as an organ ends it, only when switched on", quiet && moment.IsShowing && Engine.TimeScale < 0.95, $"{quiet}, {moment.IsShowing}, {Engine.TimeScale:0.00}");
        await Until(() => !moment.IsShowing && Engine.TimeScale >= 1.0, 400);
        Check("And over again", !moment.IsShowing && Engine.TimeScale >= 1.0, $"{Engine.TimeScale:0.00}");
        Usual();
    }

    // --- helpers

    private async Task Push(string way) { Input.ActionPress(way, 0.45f); await Frames(10); Input.ActionRelease(way); await Frames(6); }

    private async Task Face(float far, DummyMode mode = DummyMode.Idle)
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _scene.AddChild(_foe = new CombatDummy { Mode = mode, Position = Open + Vector3.Forward * far, Rotation = new Vector3(0f, Mathf.Pi, 0f) });
        Self.Restore();
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        _player.Camera.ResetPitch();
        await Frames(10);
        await Tap("shared_lock");
        await Frames(25);
    }

    private void Check(string name, bool ok, string detail) { GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})"); if (!ok) _failures++; }
    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }
}
