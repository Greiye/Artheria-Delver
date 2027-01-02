using System;
using Godot;
using ParkourClasses;

// The hall's armory: a weapon rack, an armor rack and a stand for the orbs. There is one of each thing. It is taken from its place into the
// pack, and goes back to it from there. Built around its own middle, front toward +Z.
public partial class Armory : Node3D
{
    public static readonly Vector3 Spot = new(-12.5f, 0f, -1.4f);
    public DemoPlayer Player { get; init; }

    public static void Build(TestStations hall)
    {
        hall.AddChild(new Armory { Name = "Armory", Player = hall.Player, Position = Spot, Rotation = new(0f, Mathf.Pi / 2f, 0f) });
        hall.Player.OpenPack();
    }

    public override void _Ready()
    {
        int count = PackKind.Weapons.Length;
        float apart = Mathf.Min(0.32f, 4.9f / count);       // between the orbs and the armor
        float wide = count * apart + 0.1f;
        void Board(Vector3 at, Vector3 size, bool dark = false) => YardSign.Box(this, at, size, dark ? YardSign.WoodDark : YardSign.Wood);
        foreach (float side in new[] { -0.5f, 0f, 0.5f })
        {
            Board(new(side * wide, 0.035f, 0f), new(0.08f, 0.07f, 0.5f), true);
            Board(new(side * wide, 0.66f, -0.1f), new(0.07f, 1.25f, 0.07f), true);
        }
        Board(new(0f, 1.2f, -0.06f), new(wide, 0.09f, 0.05f));
        Board(new(0f, 0.62f, -0.06f), new(wide, 0.09f, 0.05f));
        Board(new(0f, 0.1f, 0.04f), new(wide, 0.05f, 0.26f));
        YardSign.Collide(this, new(0f, 0.65f, 0f), new BoxShape3D { Size = new(wide, 1.3f, 0.3f) });
        for (int i = 0; i < count; i++) Place(PackKind.Weapons[i], new((i - (count - 1) * 0.5f) * apart, 0.125f, 0.04f), 0.7f);

        // What one class alone fights with, on a rack of its own past the crate
        if (DemoPlayer.YardRules)
        {
            const float tools = -8.1f, gap = 0.44f;
            float long_ = PackKind.Tools.Length * gap + 0.1f;
            foreach (float side in new[] { -0.5f, 0.5f }) Board(new(tools + side * long_, 0.66f, -0.14f), new(0.07f, 1.3f, 0.07f), true);
            Board(new(tools, 1.27f, -0.14f), new(long_, 0.09f, 0.05f));
            Board(new(tools, 0.62f, -0.14f), new(long_, 0.09f, 0.05f));
            Board(new(tools, 0.1f, 0.04f), new(long_, 0.05f, 0.4f));
            YardSign.Collide(this, new(tools, 0.65f, 0f), new BoxShape3D { Size = new(long_, 1.3f, 0.4f) });
            for (int i = 0; i < PackKind.Tools.Length; i++)
            {
                bool small = PackKind.Tools[i].Size.Y < 3;
                float x = tools + (i - (PackKind.Tools.Length - 1) * 0.5f) * gap;
                if (small) Board(new(x, 0.69f, 0.02f), new(0.3f, 0.04f, 0.28f));
                Place(PackKind.Tools[i], new(x, small ? 0.71f : 0.125f, 0.04f), 0.7f);
            }
        }

        // Two suits with their helmets above them
        const float armor = 3.6f;
        Board(new(armor, 0.075f, 0f), new(2f, 0.05f, 0.5f));
        Board(new(armor, 1.62f, -0.2f), new(2f, 0.1f, 0.06f));
        foreach (float side in new[] { -0.95f, 0.95f }) Board(new(armor + side, 0.85f, -0.2f), new(0.07f, 1.64f, 0.07f), true);
        YardSign.Collide(this, new(armor, 0.85f, -0.1f), new BoxShape3D { Size = new(2f, 1.7f, 0.4f) });
        foreach (var (suit, helmet, x) in new[] { ("plate_suit", "plate_helmet", -0.48f), ("leather_suit", "open_helmet", 0.48f) })
        {
            Board(new(armor + x, 0.875f, 0f), new(0.06f, 1.55f, 0.06f));
            Board(new(armor + x, 1.46f, -0.01f), new(0.4f, 0.05f, 0.05f));
            Board(new(armor + x, 1.58f, -0.1f), new(0.05f, 0.05f, 0.2f), true);
            Place(PackKind.Named(suit), new(armor + x, 0.1f, 0f), 0.95f, false, 0.12f);
            Place(PackKind.Named(helmet), new(armor + x, 0.1f, 0f), 1.75f, false, -0.12f);
        }

        // A table of bags beyond the orbs
        const float bags = -4.3f;
        Board(new(bags, 0.72f, 0f), new(1.7f, 0.06f, 0.55f));
        foreach (float side in new[] { -0.78f, 0.78f }) Board(new(bags + side, 0.35f, 0f), new(0.07f, 0.7f, 0.45f), true);
        YardSign.Collide(this, new(bags, 0.4f, 0f), new BoxShape3D { Size = new(1.7f, 0.8f, 0.55f) });
        for (int i = 0; i < PackKind.Bags.Length; i++) Place(PackKind.Bags[i], new(bags + (i - 1.5f) * 0.42f, 0.75f, 0f), 0.35f);

        // A crate of things to throw, in front of the bags' end
        const float crate = -5.7f;
        foreach (float y in new[] { 0.06f, 0.24f, 0.42f })
            foreach (float side in new[] { -1f, 1f }) { Board(new(crate, y, side * 0.24f), new(0.7f, 0.14f, 0.03f)); Board(new(crate + side * 0.34f, y, 0f), new(0.03f, 0.14f, 0.46f)); }
        Board(new(crate, 0.3f, 0f), new(0.66f, 0.03f, 0.46f), true);
        YardSign.Collide(this, new(crate, 0.25f, 0f), new BoxShape3D { Size = new(0.7f, 0.5f, 0.5f) });
        for (int i = 0; i < 6; i++)
        {
            var one = Throwables.All[i % 2].Model();
            (one.Position, one.RotationDegrees) = (new(crate - 0.22f + 0.22f * (i / 2), i % 2 == 0 ? 0.34f : 0.4f, i % 2 == 0 ? -0.1f : 0.12f), new(0f, i * 40f, i % 2 == 0 ? 0f : 12f));
            AddChild(one);
        }
        AddChild(new Interactable
        {
            Name = "Throwables", Position = new(crate, 0f, 0.35f), AnchorHeight = 0.6f, Range = 1.9f, Called = "Throwables", Prompt = () => "Fill up on nets and smoke grenades",
            Act = () => { Player.Classes.Items.Refill(); Player.Found("Nets and smoke grenades"); },
        });

        // A grindstone beyond the crate: edges honed and armor mended
        const float stone = -6.9f;
        foreach (float side in new[] { -0.2f, 0.2f }) { Board(new(stone, 0.3f, side), new(0.5f, 0.6f, 0.06f), true); Board(new(stone, 0.03f, side), new(0.7f, 0.06f, 0.1f), true); }
        AddChild(new MeshInstance3D
        {
            Name = "Grindstone", Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.3f, Height = 0.12f, RadialSegments = 10, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.55f, 0.53f, 0.5f), Roughness = 1f }, Position = new(stone, 0.62f, 0f), RotationDegrees = new(90f, 0f, 0f),
        });
        YardSign.Collide(this, new(stone, 0.45f, 0f), new BoxShape3D { Size = new(0.7f, 0.9f, 0.5f) });
        AddChild(new Interactable
        {
            Name = "Grindstone", Position = new(stone, 0f, 0.35f), AnchorHeight = 0.9f, Range = 1.9f, Called = "Grindstone", Prompt = () => Player.Wear.Any ? "Hone edges and mend armor" : "Nothing is worn",
            Act = () => { if (!Player.Mend()) Player.Flash("Nothing is worn"); },
        });

        const float orbs = -3f;
        YardSign.Pedestal(this, new(orbs, 0f, 0f), 0.9f);
        foreach (var (orb, x) in new[] { (PackKind.Orbs[0], -0.25f), (PackKind.Orbs[1], 0f), (PackKind.Orbs[2], 0.25f) }) Place(orb, new(orbs + x, 0.98f, 0f), 0.25f);
        SpellBoard(new(orbs, 1.95f, -0.3f));
    }

    // How the missile becomes another spell, a column for each: what it is made of, how it flies, what it does, what it costs
    private void SpellBoard(Vector3 middle)
    {
        const float wide = 1.9f, high = 1.05f, first = 0.34f, column = (wide - first - 0.08f) / 3f, top = high * 0.5f;
        var spell = SpellOrbs.MissileSpell.Magic;
        YardSign.Box(this, middle, new(wide, high, 0.05f), YardSign.WoodDark);
        foreach (float side in new[] { -0.5f, 0.5f }) YardSign.Box(this, new(middle.X + side * (wide - 0.1f), (middle.Y + top) * 0.5f, middle.Z - 0.05f), new(0.08f, middle.Y + top, 0.06f), YardSign.Wood);
        void Write(string text, float x, float y, int size, Color color, float room = column) => AddChild(new Label3D
        {
            Text = text, Position = middle + new Vector3(x, top - y, 0.03f), PixelSize = 0.001f, FontSize = size, OutlineSize = 8, Modulate = color, Width = room / 0.001f,
            AutowrapMode = TextServer.AutowrapMode.Word, LineSpacing = -4f,
        });
        Write("One spell, four settings", 0f, 0.1f, 72, YardSign.Paint, wide);
        string[][] rows =
        [
            ["", spell.Name, "Fireball", "Ice Spike"],
            ["Made of", "Force", "Heat", "Cold"],
            ["Flies", "Curves to the target", "Slow, in an arc", "Fast and straight"],
            ["On a hit", "A small shove", "Bursts and burns", "Pierces and chills"],
            ["Mana", $"{spell.Mana:0}", "30", "20"],
        ];
        Color[] paints = [YardSign.Paint, spell.Color, CombatFx.Fire, CombatFx.Frost];
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < 4; c++)
                Write(rows[r][c], c == 0 ? -wide * 0.5f + 0.04f + first * 0.5f : -wide * 0.5f + 0.04f + first + (c - 0.5f) * column, 0.26f + 0.145f * r, r == 0 ? 50 : 42, r == 0 || c == 0 ? paints[c] : Colors.White, c == 0 ? first : column);
        Write("Change the settings and the missile becomes another spell. The purple orb casts the missile.", 0f, 0.97f, 34, YardSign.Paint, wide);
    }

    // On its lowest point, or, with grounded false, as it was modelled
    private void Place(PackKind kind, Vector3 at, float reachAt, bool grounded = true, float aside = 0f)
    {
        var spot = new Node3D { Name = kind.Id, Position = at };
        AddChild(spot);
        var model = kind.Model();
        if (grounded) model.Position = Vector3.Up * -PackKind.Around(model).Position.Y;
        spot.AddChild(model);
        void Show() => model.Visible = !Player.Has(kind.Id);
        Player.PackChanged += Show;
        TreeExiting += () => { if (IsInstanceValid(Player)) Player.PackChanged -= Show; };
        Show();
        string name = kind.Name.ToLowerInvariant();
        spot.AddChild(new Interactable
        {
            Name = "Use", Position = new(aside, 0f, 0.35f), AnchorHeight = reachAt, Range = 1.9f, Called = kind.Name,
            Prompt = () => Player.Has(kind.Id) ? $"Put back the {name}" : $"Take the {name}",
            Act = () => Use(kind),
        });
    }

    private void Use(PackKind kind)
    {
        if (Player.Has(kind.Id)) Player.Flash(Player.Discard(kind.Id) ? $"{kind.Name} put back" : $"Empty the {kind.Name.ToLowerInvariant()} first");
        else if (Player.Shoulder(kind)) Player.Found(kind.Name);
        else Player.Flash($"No room for the {kind.Name.ToLowerInvariant()}");
    }
}
