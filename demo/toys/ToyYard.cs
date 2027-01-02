using Godot;
using ParkourClasses;

// The toy corner of the training yard: the rack, people to summon in front of a wall to nail them to, a gallows to hang a rope over, and barrels to throw.
// Only in the game's yard (DemoPlayer.YardRules), so that the tests keep their clear ground.
public partial class ToyYard : Node3D
{
    public static readonly Vector3 Spot = new(21f, 0f, 1.2f);           // the middle of the rack, its front to +Z
    public static readonly Vector3 Gallows = new(26.2f, 0f, 3.4f);      // the beam lies along Z over this
    public const float BeamHigh = 4.2f;
    public static readonly Vector3 People = new(28.6f, 0f, 7f);         // the first of them. The long wall is behind them
    public static readonly TestStations.Station Station = new("Toys", "Take one off the rack, summon people, and have at them. {orb_use} uses a toy, {toy_alt} does its other thing", 8, new(22f, 0.1f, 9f), -Mathf.Pi / 2f);

    private static readonly (ToyKind Kind, string Name, string What)[] Rack =
    [
        (ToyKind.Nailgun, "nailgun", "Pins people to walls\nNails are handholds"), (ToyKind.Lasso, "lasso", "Aim at the neck or chest\nTie the end to anything"), (ToyKind.Flamethrower, "flamethrower", "Fire spreads\nGrease burns"),
        (ToyKind.Grease, "grease flask", "Nobody stays upright\nMind your own feet"), (ToyKind.Wand, "telekinesis wand", "Lift, carry, hurl\nPeople and things"),
    ];

    public DemoPlayer Player { get; init; }
    private readonly CombatDummy[] _people = new CombatDummy[4];
    public CombatDummy Person(int i) => IsInstanceValid(_people[i]) ? _people[i] : null;

    public static void Build(TestStations hall) => hall.GetParent().CallDeferred(Node.MethodName.AddChild, new ToyYard { Name = "ToyYard", Player = hall.Player });      // beside the signs: those go with the HUD

    public override void _Ready()
    {
        const float apart = 1.15f;
        float wide = Rack.Length * apart + 0.1f;
        var rack = new Node3D { Position = Spot };
        AddChild(rack);
        YardSign.Box(rack, new(0f, 0.9f, 0f), new(wide, 0.07f, 0.5f), YardSign.Wood);
        YardSign.Box(rack, new(0f, 1.55f, -0.3f), new(wide, 0.55f, 0.05f), YardSign.Wood);
        foreach (float side in new[] { -0.5f, 0f, 0.5f }) YardSign.Box(rack, new(side * (wide - 0.1f), 0.92f, -0.28f), new(0.09f, 1.84f, 0.09f), YardSign.WoodDark);
        foreach (float side in new[] { -0.5f, 0f, 0.5f }) YardSign.Box(rack, new(side * (wide - 0.1f), 0.44f, 0.2f), new(0.07f, 0.88f, 0.07f), YardSign.WoodDark);
        YardSign.Collide(rack, new(0f, 0.9f, 0f), new BoxShape3D { Size = new(wide, 1.8f, 0.6f) });
        for (int i = 0; i < Rack.Length; i++) Place(rack, Rack[i].Kind, Rack[i].Name, Rack[i].What, (i - (Rack.Length - 1) * 0.5f) * apart);

        foreach (float side in new[] { -1.9f, 1.9f }) Timber(Gallows + new Vector3(0f, BeamHigh * 0.5f, side), new(0.3f, BeamHigh, 0.3f), true);
        Timber(Gallows + Vector3.Up * (BeamHigh + 0.15f), new(0.3f, 0.3f, 4.6f), false);
        AddChild(new SummonPost { What = "people to play with", There = () => System.Array.Exists(_people, p => IsInstanceValid(p) && !p.IsQueuedForDeletion() && p.Combatant.IsAlive), Call = Summon, Position = new(21.6f, 0f, 12.4f) });
        foreach (var at in new Vector3[] { new(24f, 0.6f, 13.2f), new(24.9f, 0.6f, 13.5f), new(24.3f, 0.6f, 14.2f) }) AddChild(new Prop { Kind = PropKind.Barrel, Position = at });
    }

    private void Timber(Vector3 at, Vector3 size, bool post)
    {
        var mesh = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at };
        AddChild(mesh);
        YardModel.Rim(mesh, size, true, post);
        YardSign.Collide(this, at, new BoxShape3D { Size = size });
    }

    private void Place(Node3D rack, ToyKind kind, string name, string what, float x)
    {
        var model = Toy.Make(kind, Player).Model;
        (model.Position, model.Rotation) = (new(x - 0.12f, kind == ToyKind.Lasso ? 1.05f : 1.08f, 0.05f), new(0f, kind == ToyKind.Grease ? 0f : -Mathf.Pi / 2f - 0.25f, 0f));
        rack.AddChild(model);
        void Show() => model.Visible = !Player.HasToy(kind);
        Player.ToysChanged += Show;
        TreeExiting += () => { if (IsInstanceValid(Player)) Player.ToysChanged -= Show; };
        rack.AddChild(new Label3D { Text = $"{char.ToUpper(name[0])}{name[1..]}\n{what}", Position = new(x, 1.55f, -0.27f), PixelSize = 0.0026f, FontSize = 32, OutlineSize = 6, Modulate = YardSign.Paint });
        rack.AddChild(new Interactable
        {
            Name = kind.ToString(), Position = new(x, 0f, 0.3f), AnchorHeight = 1.35f, Range = 1.7f, Called = name,
            Prompt = () => Player.HasToy(kind) ? $"Put the {name} back" : $"Take the {name}", Act = () => { if (Player.HasToy(kind)) Player.ReturnToy(kind); else Player.TakeToy(kind); },
        });
    }

    // They stand there and let it happen
    public void Summon(bool on)
    {
        foreach (var one in _people) if (IsInstanceValid(one)) one.QueueFree();
        if (!on) return;
        var squad = new EnemySquad(new EnemyTuning { Chase = false, Attack = false, Block = false, Dodge = false, GetUp = false, Kneel = false });
        string[] kinds = ["Fighter", "Brawler", "Rogue", "Grappler"];
        for (int i = 0; i < _people.Length; i++) Player.Watch(_people[i] = Player.MakeFoe(kinds[i], People + new Vector3(0f, -0.05f, i * 1.7f), squad, Mathf.Pi / 2f));
    }
}
