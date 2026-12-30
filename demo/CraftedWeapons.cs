using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;
using WeaponCrafting;
using Made = WeaponCrafting.Weapon;
using Slot = ParkourWeapons.Weapon;

// Puts the weapons made at the bench in the player's hands, with the numbers they were made with. Fighting wears them too.
public partial class CraftedWeapons : Node
{
    public const int Most = 6, MostBows = 3;      // the last ones used, so the next-weapon button isn't a long way round
    // At a swing this fast, m/s at the head, one takes as long as the game's own knife or hammer
    public const float KnifeSpeed = 11.5f, ClubSpeed = 14f;
    private const float PickReach = 1.3f, Sighted = 10f;    // metres. Arrows land on the dot that far away, as on the bench's range

    public DemoPlayer Player { get; init; }
    public static string Folder = "user://weapons";     // shared with the bench
    public Dictionary<Made, WeaponItem> Carried { get; } = new();
    public Dictionary<Bow, WeaponItem> Bows { get; } = new();
    public ArrowFlock Arrows { get; private set; }
    public Dictionary<string, int> Quiver { get; } = new();
    public ArrowKind Nocked { get; private set; } = Bow.Arrows["broadhead"];
    public static readonly (string Id, int Most)[] Full = [("broadhead", 12), ("blunt", 8)];

    private readonly HashSet<Made> _worn = new();
    private readonly HashSet<Bow> _shot = new();
    private Practice _practice;

    public override void _Ready()
    {
        _practice = new(Player.Familiarity);
        AddChild(Arrows = new ArrowFlock
        {
            Name = "Arrows", Shooter = Player.GetRid(), Mask = 1u | Player.Weapons.TargetLayers, SurfaceOf = SurfaceOf,
            Holder = (a, on, at) => Fighter(on)?.GetChildren().OfType<WoundMarks>().FirstOrDefault()?.Into(at, a.Speed),
        });
        Arrows.Hit += Land;
        Refill();
        Player.Restarted += () => { Arrows.Clear(); Refill(); };
        Player.Weapons.Tired += () => Player.Flash("Arms too tired to hold it");
        Player.Weapons.CantShoot += noString => Player.Flash(noString ? "The string has worn through. Fit a new one at the bench" : $"No {Nocked.Name.ToLowerInvariant()} arrows left. Walk over one to pick it up");
        foreach (var file in WeaponBench.Newest(Folder, Most)) Try(file, json => Carry(WeaponFile.Read(json)));
        foreach (var file in WeaponBench.Newest(Folder, MostBows, WeaponBench.BowEnding)) Try(file, json => Carry(Bow.Read(json)));
    }

    private static void Try(string file, Action<string> carry)
    {
        try { carry(FileAccess.GetFileAsString(file)); }
        catch (Exception e) { GD.PushWarning($"{file}: {e.Message}"); }
    }

    public WeaponItem Carry(Made w)
    {
        bool knife = w.Kind == WeaponKind.Knife && w.Form.Hands == 1;
        WeaponBench.Tell(_practice, w);
        var item = new WeaponItem
        {
            Id = _practice.KeyOf(w.Id), Name = w.Name, Slot = knife ? Slot.Knife : Slot.Hammer,
            Made = new MadeWeapon { Struck = what => Wear(w, what) },
        };
        Fit(w, item);
        item.Made.Mesh = MeshOf(w);
        Carried[w] = item;
        Player.Weapons.Items.Add(item);
        return item;
    }

    // The bench's numbers in the game's terms
    private void Fit(Made w, WeaponItem item)
    {
        var s = w.Measure();
        bool knife = w.Kind == WeaponKind.Knife;
        float swing = (float)Math.Max(s.Cut, s.Blunt), tip = (float)(w.Handle.Ends.lo + s.Length - w.GripY);
        var made = item.Made;
        (made.Swing, made.Stab, made.Throw) = (swing, swing * 5f / 3f, swing * 2f);     // as the game's own knife does
        made.Reach = knife ? Player.Weapons.KnifeReach + tip - 0.245f : Player.Weapons.HammerReach + tip - 0.565f;      // longer than theirs, or shorter
        made.Pace = Mathf.Clamp((knife ? KnifeSpeed : ClubSpeed) / (float)s.Speed * Mathf.Max(1f, tip / 0.565f), 0.75f, 1.6f);      // a long one has further to go
        made.Long = w.Form.Hands == 2 ? InBoth(w, s) : null;
        // Two hands turn it about a point between them, so its length costs less
        if (made.Long != null) made.Pace = Mathf.Clamp((float)Math.Sqrt(s.Time / 0.085), 0.85f, 1.5f);
        Player.Familiarity.SetWeight(item.Id, (float)s.Mass);
    }

    // ---- In both hands ----

    // How far up from the near end the grip is: near the middle of a staff, a little way up a long club
    private static double GripUp(Made w, double length) => w.Handle.Size == Size.Staff ? Math.Clamp(length * 0.42, 0.55, 0.85) : 0.24;

    private static ArrayMesh MeshOf(Made w) => w.Form.Hands == 2 ? Meshes.InHand(w, w.Handle.Ends.lo + GripUp(w, w.Measure().Length)) : Meshes.InHand(w);

    private static LongWeapon InBoth(Made w, Stats s)
    {
        bool staff = w.Handle.Size == Size.Staff;
        float butt = (float)GripUp(w, s.Length), tip = (float)s.Length - butt;
        return new LongWeapon
        {
            Tip = tip, Butt = butt, Ready = staff ? StaffPose.Ready : StaffPose.Club, Hands = staff ? StaffPose.Hands : new(0f, -0.14f),
            Moves = w.Form.Moves.Select(m => Moving(m, staff, w.Kind == WeaponKind.Knife && w.HasHead)).ToArray(),
        };
    }

    // The bench's moves as the game shows them. A long club is swung as a sword is
    private static LongMove Moving(Move m, bool staff, bool blade)
    {
        var shown = (m.Name, staff) switch
        {
            ("spin", _) => new LongMove("Spin", StaffPose.Spin) { BothEnds = true, Spins = true, Hands = StaffPose.Close },
            ("sweep", _) => new LongMove("Sweep", StaffPose.Sweep) { Low = true, Cuts = blade },
            ("thrust" or "stab", true) => new LongMove("Thrust", StaffPose.Thrust) { Point = true, Cuts = blade },
            ("thrust" or "stab", _) => new LongMove("Thrust", t => BladePose.Cut(Vector2.Zero, t)) { Point = true, Cuts = blade },
            (_, true) => new LongMove("Two-handed swing", StaffPose.Chop) { Cuts = blade },
            ("overhead", _) => new LongMove("Overhead", t => BladePose.Cut(new Vector2(0f, 1f), t)),
            ("two-handed swing", _) => new LongMove("Two-handed swing", t => BladePose.Cut(new Vector2(0.75f, 0.66f), t)),
            _ => new LongMove(blade ? "Slash" : "Swing", t => BladePose.Cut(new Vector2(-0.9f, 0.3f), t)) { Cuts = blade },
        };
        return shown with { Damage = (float)m.Damage, Time = (float)m.Time };
    }

    // Bodies are softer than wood, and walls harder
    private void Wear(Made w, GodotObject what)
    {
        int cuts = w.Head?.Ops.Count ?? 0;
        var hit = w.Strike(what is CharacterBody3D ? 0.5 : what is IDamageable and not IStructure ? 1 : 1.4);
        _worn.Add(w);
        Fit(w, Carried[w]);
        // Most blows leave the shape alone
        if (hit is Hit.HeadOff or Hit.Snapped || (w.Head?.Ops.Count ?? 0) != cuts) Carried[w].Made.Mesh = MeshOf(w);
        if (hit == Hit.Fine) return;
        Player.Flash(hit switch
        {
            Hit.Loose => $"{w.Name} is working loose",
            Hit.HeadOff => $"The head came off the {w.Name.ToLowerInvariant()}. Bind it again at the bench",
            Hit.Snapped => $"The handle of the {w.Name.ToLowerInvariant()} snapped. Fit a new one at the bench",
            _ => $"{w.Name} is broken",
        });
    }

    // ---- Bows ----

    public WeaponItem Carry(Bow b)
    {
        WeaponBench.Tell(_practice, b);
        var s = b.Measure();
        var bent = new Mesh[13];        // each shape is built once, the first time it is drawn that far
        string key = _practice.KeyOf(b.Id);
        var item = new WeaponItem
        {
            Id = key, Name = b.Name, Slot = Slot.Bow,
            Made = new MadeWeapon
            {
                Bow = new MadeBow
                {
                    QuickTime = (float)s.QuickTime, DrawTime = (float)s.DrawTime, Hold = (float)s.Hold, Sway = (float)(s.Sway / 0.8), Room = b.CanDraw(WeaponCrafting.Stance.Crouched),
                    Shape = drawn => { int n = Mathf.RoundToInt(drawn * 12f); return bent[n] ??= Meshes.Bake(BowMesh.Build(b, n / 12.0)); },
                    Nock = drawn => (float)BowMesh.NockAt(b, Mathf.RoundToInt(drawn * 12f) / 12.0),
                    Arrow = () => Quiver[Nocked.Id] > 0 ? ArrowFlock.Mesh(Nocked) : null,
                    Strung = () => !b.Broken,
                    Power = drawn => { var (speed, damage) = b.Loose(drawn, Bow.Arrows["broadhead"]); return ((float)speed, (float)damage); },
                    Shot = () => Fray(b),
                    NextArrow = () => Nock(Nocked.Id == "blunt" ? "broadhead" : "blunt"),
                    Loose = (from, way, drawn) => Loose(b, key, from, way, drawn),
                },
            },
        };
        Bows[b] = item;
        Player.Weapons.Items.Add(item);
        return item;
    }

    private void Refill() { foreach (var (id, most) in Full) Quiver[id] = most; }

    public void Nock(string arrow)
    {
        Nocked = Bow.Arrows[arrow];
        Player.Flash($"{Nocked.Name}, {Quiver[arrow]} left");
    }

    private readonly Dictionary<ArrowFlock.Arrow, string> _from = new();     // which bow, for what the hands learn

    private void Loose(Bow b, string key, Vector3 from, Vector3 way, float drawn)
    {
        var (speed, damage) = b.Loose(drawn, Nocked);
        var arrow = Arrows.Fire(Nocked, from, way * (float)speed + Vector3.Up * (Arrows.Gravity * Sighted / (float)speed / 2f), damage * (Player.Weapons.Familiarity?.Damage(key) ?? 1f));
        arrow.Draw = drawn;
        foreach (var old in _from.Keys.Where(a => !Arrows.All.Contains(a)).ToArray()) _from.Remove(old);
        _from[arrow] = key;
        Quiver[Nocked.Id]--;
    }

    private void Fray(Bow b)
    {
        b.Shots++;
        _shot.Add(b);
        if (b.Broken) Player.Flash("The string wore through on that shot. Fit a new one at the bench");
    }

    private static Combatant Fighter(Node on) => on?.GetChildren().OfType<Combatant>().FirstOrDefault();

    // The course's own names for what things are made of. Metal turns an arrow as rock does
    private static string SurfaceOf(Node3D on) => HitSounds.SurfaceOf(on) switch { "metal" => "stone", "" => "ground", var made => made };

    // A blow like any other from here on: guards, parts of the body and balance have their say
    private void Land(ArrowFlock.Arrow a, Node3D on, string surface, Vector3 at)
    {
        bool blunt = !a.Kind.Sticks, hurt = false;
        float damage = (float)a.Damage;
        Vector3 way = a.Speed.Normalized();
        var weapons = Player.Weapons;
        if (Fighter(on) is { } foe)
        {
            float health = foe.Health;
            var result = foe.Take(new HitInfo
            {
                Source = Player.Classes.Self, Damage = damage, Direction = (way with { Y = 0f }).Normalized(), Ranged = true, At = at, Cuts = !blunt,
                Poise = blunt ? 35f : 6f + 10f * a.Draw, Knockback = blunt ? 4f + 6f * a.Draw : 1f + 2f * a.Draw, Stun = blunt ? 0.3f : 0f,      // as the Ranger's
            });
            a.Turned = result != HitResult.Hit;
            hurt = foe.Health < health;
            weapons.Sounds?.Play(a.Turned ? "clang" : blunt ? "punch" : "cut", at, -1f);
        }
        else
        {
            if (on is IDamageable thing) hurt = thing.TakeHit(damage, at, way) > 0f;
            weapons.Sounds?.Meet(blunt ? Slot.Hammer : Slot.Knife, on, at, damage, !blunt);
        }
        weapons.Familiarity?.Earn(_from.GetValueOrDefault(a), ParkourWeapons.ParkourWeapons.ThrowXp, hurt);
        _from.Remove(a);
    }

    // Arrows lying about, in the walls and in the fallen are gathered by walking up to them
    public override void _PhysicsProcess(double delta)
    {
        if (Arrows.All.Count == 0 || !Player.Classes.Self.IsAlive) return;
        var got = Arrows.PickNear(Player.GlobalPosition + Vector3.Up * 0.9f, PickReach, a => !(OwnerOf(a.Node) is { IsAlive: true }));
        if (got.Count == 0) return;
        foreach (var kind in got) Quiver[kind.Id]++;
        Player.Weapons.Sounds?.Play("knife_draw", Player.GlobalPosition + Vector3.Up, -8f, 1.3f);
        Player.Flash(got.Count == 1 ? $"{got[0].Name} back" : $"{got.Count} arrows back");
    }

    private static Combatant OwnerOf(Node node)
    {
        for (; node != null; node = node.GetParent()) if (node is CharacterBody3D body) return Fighter(body);
        return null;
    }

    public override void _ExitTree()
    {
        foreach (var w in _worn) WeaponBench.Write(Folder, w);
        foreach (var b in _shot) WeaponBench.Store(Folder, b.Id + WeaponBench.BowEnding, b.Write());
    }
}
