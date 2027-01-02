using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The rules of the training grounds: there is always a class, it starts with empty hands and takes its weapons from the racks, nobody to fight is
// there until a button is pressed for them, and whoever is beaten stays down and fades away.
public partial class DemoPlayer
{
    // Off in the suites under tests/, which bring their own enemies and press the buttons of a player without a class. A test of these rules switches it on
    public static bool YardRules { get; set; } = !OS.GetCmdlineArgs().Any(a => a.Contains("res://tests/"));
    public const string FirstClass = "Fighter";
    private const float DeadLie = 3f, DeadFade = 0.8f;      // seconds a beaten enemy lies there, the last of them fading

    // What can be picked, in the order the lists have it
    public static string[] PickNames => YardRules ? [.. ClassNames.Skip(1)] : ClassNames;

    private readonly Dictionary<CombatDummy, float> _dead = new();
    private bool _leftYard;
    public bool InYard => YardRules && HasPack && !_leftYard;

    // For a story or a place of its own on the same map: there the weapons are what it hands out, or the class's own from the start
    public void LeaveYard()
    {
        if (!YardRules || _leftYard) return;
        _leftYard = true;
        Classes.Lacks = null;
        foreach (var slot in new[] { Weapon.Pistol, Weapon.Knife, Weapon.Hammer }) if (!Weapons.Items.Exists(i => i.IsOwn && i.Slot == slot)) Weapons.Items.Add(WeaponItem.Own(slot));
        Weapons.Restock();
        if (Classes.OwnBlade is { } blade && !Classes.Carried.Contains(blade)) Classes.Carry([blade, .. Classes.Carried]);
        TakeFirstWeapon();
        if (_orbItems != null) CarryOrbs(_packedOrbs);
    }

    // Parkour is for those who train it, everywhere but in the campaign, where it is learned a move at a time and the temple can't be climbed without
    public bool Gated => YardRules && !Story && Learning == null && !Bare;
    public bool Story { get; set; }

    // A course is run as the Parkour class, at the agility it is made for: no less than the class has, unless being clumsy is the point of it. After it
    // the class from before comes back, if the player has not picked another
    private string _before;
    public const int Clumsy = 5;
    public void RunAs(int? rating)
    {
        if (rating == null)
        {
            if (_before != null && HomeClass == "Parkour") UseClass(_before);
            _before = null;
            return;
        }
        if (!Classes.Trained)
        {
            _before ??= HomeClass;
            UseClass("Parkour");
            Flash("Parkour class for the course");
        }
        if (GameMode.Debug) return;
        int own = Classes.Kit.Definition.Agility;
        Motor.Agility.Rating = rating <= Clumsy ? rating.Value : Mathf.Max(own, rating.Value);
    }

    private void SetUpYard()
    {
        if (!YardRules) return;
        _enemies = false;
        FoeTuning.GetUp = false;
        UseClass(FirstClass);
    }

    // What the class fights with that has to be in the pack for it, or null for bare hands and feet
    public static PackKind ToolOf(ClassKit kit) => PackKind.Named(kit?.Definition.Name switch
    {
        null => "",
        "Shieldbearer" => "shield", "Gunslinger" => "pistol", "Duelist" => WeaponFamiliarity.Foil, "Staff Fighter" => WeaponFamiliarity.Staff, "Stick Fighter" => WeaponFamiliarity.Sticks, "Bard" => "instrument",
        _ => kit.Prop switch { KitProp.Bow => "bow", KitProp.Staff => "wizard_staff", KitProp.Hatchet => WeaponFamiliarity.Axe, KitProp.Cards => "cards", _ => "" },
    });

    private void CheckTool()
        => Classes.Lacks = InYard && ToolOf(Classes.Kit?.InHand) is { } tool && Pack.Find(tool.Id) == null ? tool.Name.ToLowerInvariant() : null;

    // The pistol, knives and hammer that ParkourWeapons has are there when the pack has them
    private void HoldOwn()
    {
        if (!InYard) return;
        foreach (var (slot, id) in new[] { (Weapon.Pistol, "pistol"), (Weapon.Knife, "throwing_knives"), (Weapon.Hammer, WeaponFamiliarity.Hammer) })
        {
            bool has = Pack.Find(id) != null, had = Weapons.Items.Exists(i => i.IsOwn && i.Slot == slot);
            if (has && !had) { Weapons.Items.Add(WeaponItem.Own(slot)); Weapons.Restock(); }
            else if (!has && had)
            {
                if (Weapons.Item is { IsOwn: true } now && now.Slot == slot) Weapons.Draw(Weapon.None);
                Weapons.Items.RemoveAll(i => i.IsOwn && i.Slot == slot);
            }
        }
    }

    // Every weapon out of the pack, for a start with empty hands. Bags, armor and orbs stay
    public void EmptyHands()
    {
        foreach (var laid in Pack.All.Where(l => PackKind.Named(l.Id) is { IsWeapon: true }).ToArray()) Pack.Lift(laid.Id);
        Repacked();
    }

    // Into the pack, with a light pack to hang it across when the belt is no place for it
    public bool Shoulder(PackKind kind) => Pocket(kind) || (!_bags.ContainsKey("back") && Pocket(PackKind.Named("light_pack")) && Pocket(kind));

    // The buttons that call them: practice enemies, those that fight back, allies and the swordsman. Pressed again, they are sent away
    private void AddSummoners(Node map)
    {
        void Post(string what, Vector3 at, System.Func<bool> there, System.Action<bool> call) => map.AddChild(new SummonPost { What = what, There = there, Call = call, Position = at with { Y = 0f } });
        Post("practice enemies", Arena + new Vector3(-3.5f, 0f, 1f), () => _dummies.Exists(Stands), on => { Enemies = false; Enemies = on; });
        Post("enemies that fight", FoeArena + new Vector3(-3f, 0f, 1f), () => _foes.Exists(Stands), on => { FoesOn = false; FoesOn = on; });
        Post("allies", FoeArena + new Vector3(3f, 0f, 1f), () => _allies.Exists(Stands), on => { AlliesOn = false; AlliesOn = on; });
        Post("the swordsman", SwordYard + new Vector3(3.4f, 0f, 1f), () => _swordsman is { } s && Stands(s), CallSwordsman);
    }

    private static bool Stands(CombatDummy foe) => IsInstanceValid(foe) && !foe.IsQueuedForDeletion() && foe.Combatant.IsAlive;

    private CombatDummy _swordsman;
    private void CallSwordsman(bool on)
    {
        if (IsInstanceValid(_swordsman)) _swordsman.QueueFree();
        _swordsman = null;
        if (!on) return;
        _swordsman = new CombatDummy { Mode = DummyMode.Sword, StaysDown = YardRules, Position = SwordYard + new Vector3(2.5f, -0.05f, -4f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        GetParent().AddChild(_swordsman);
        Hear(_swordsman.Striker, _swordsman.Combatant);
        HearFoe(_swordsman);
    }

    // Gone some time after they are dead, as the yard's own are
    private readonly System.Collections.Generic.List<CombatDummy> _watched = new();
    public void Watch(CombatDummy one) => _watched.Add(one);

    private void TickYard(float dt)
    {
        if (!YardRules) return;
        CheckTool();
        void Look(CombatDummy foe)
        {
            if (!IsInstanceValid(foe) || foe.IsQueuedForDeletion()) return;
            if (foe.Combatant.IsAlive || foe.Holders.Count > 0) { _dead.Remove(foe); return; }
            float lay = _dead[foe] = _dead.GetValueOrDefault(foe) + dt;
            if (lay < DeadLie - DeadFade) return;
            if (lay < DeadLie) { Dojo.Fade(foe, (lay - DeadLie + DeadFade) / DeadFade); return; }
            _dead.Remove(foe);
            foe.QueueFree();
        }
        foreach (var one in _watched) Look(one);
        _watched.RemoveAll(d => !IsInstanceValid(d) || d.IsQueuedForDeletion());
        foreach (var dummy in _dummies) Look(dummy);
        if (!FoeTuning.GetUp) foreach (var foe in _foes) Look(foe);
        if (_swordsman != null) Look(_swordsman);
        _dummies.RemoveAll(d => !IsInstanceValid(d) || d.IsQueuedForDeletion());
        _foes.RemoveAll(f => !IsInstanceValid(f) || f.IsQueuedForDeletion());
    }
}

// A post with a button on it that calls someone to fight, or sends them away
public partial class SummonPost : Node3D
{
    public string What { get; init; }
    public System.Func<bool> There { get; init; }
    public System.Action<bool> Call { get; init; }

    public override void _Ready()
    {
        YardSign.Pedestal(this, Vector3.Zero, 0.95f);
        AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.21f, Height = 0.12f, RadialSegments = 12, Rings = 1 }, Position = Vector3.Up * 1.06f,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.75f, 0.16f, 0.12f), Roughness = 0.45f },
        });
        AddChild(new Interactable { Name = "Use", Range = 2.2f, AnchorHeight = 1.5f, Called = "Summon", Prompt = () => There() ? $"Send {What} away" : $"Summon {What}", Act = () => Call(!There()) });
    }
}
