using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourDialogue;

// A place to hear every language: one of each people in a ring, before a stone with their writing on it, and a post in the middle that sets how much
// the player knows. Nothing is learned or lost here, and it isn't part of the campaign. What they say is in dialogue/languages/speakers.dialogue.
public partial class SpeakersRing : Node3D
{
    public static readonly Vector3 Site = new(-1600f, 0f, 0f), Start = new(0f, 0.1f, 0f);
    public const string Talks = "res://dialogue/languages/speakers.dialogue";
    public static SpeakersRing Now { get; private set; }

    public DemoPlayer Player { get; init; }
    public int Level { get; set; } = 3;                     // how many of the five groups of words are known, in the order they are taught
    public Dictionary<string, Townsfolk> People { get; } = new();
    public Conversation Talking { get; private set; }

    // Stand-ins: everybody about town is the one soldier, in other clothes and sizes
    private static readonly (string Tongue, string Speaker, float Size, Color Shirt, Color Pants)[] Folk =
    [
        ("Elven", "elf", 1.03f, new(0.2f, 0.5f, 0.42f), new(0.75f, 0.72f, 0.6f)), ("Orcish", "orc", 1.12f, new(0.32f, 0.4f, 0.18f), new(0.25f, 0.16f, 0.1f)),
        ("Infernling", "infernling", 1f, new(0.5f, 0.12f, 0.18f), new(0.15f, 0.08f, 0.14f)), ("Halfling", "halfling", 0.62f, new(0.8f, 0.6f, 0.2f), new(0.35f, 0.22f, 0.12f)),
        ("Beastmen", "beastman", 1.08f, new(0.45f, 0.32f, 0.2f), new(0.3f, 0.24f, 0.18f)), ("Giant", "giant", 1.7f, new(0.36f, 0.4f, 0.46f), new(0.24f, 0.22f, 0.24f)),
        ("Catfolk", "catfolk", 0.97f, new(0.27f, 0.42f, 0.22f), new(0.33f, 0.24f, 0.15f)),
    ];

    public static SpeakersRing Open(DemoPlayer player)
    {
        var ring = new SpeakersRing { Name = "SpeakersRing", Player = player, Position = Site };
        player.GetParent().AddChild(ring);
        return ring;
    }

    public override void _Ready()
    {
        Now = this;
        Block(new(0f, -0.5f, 0f), new(30f, 1f, 30f), new(0.36f, 0.38f, 0.34f));
        for (int i = 0; i < Folk.Length; i++) Place(i);
        Block(new(0f, 0.5f, 2.2f), new(0.5f, 1f, 0.3f), new(0.45f, 0.36f, 0.24f));
        AddChild(new Interactable
        {
            Name = "Post", Called = "How much you know", Position = new(0f, 0f, 2.2f), AnchorHeight = 1.2f, Prompt = () => $"You know: {Known}. Change it",
            Enabled = () => !IsInstanceValid(Talking), Act = () => Level = (Level + 1) % (Elven.Groups.Length + 1),
        });
        Block(new(1.6f, 0.5f, 2.2f), new(0.5f, 1f, 0.3f), new(0.3f, 0.36f, 0.44f));
        AddChild(new Interactable
        {
            Name = "World", Called = "Real-world languages", Position = new(1.6f, 0f, 2.2f), AnchorHeight = 1.2f, Prompt = () => $"Real-world languages: {(Tongues.RealWorld ? "on, Catfolk is Spanish" : "off")}",
            Enabled = () => !IsInstanceValid(Talking), Act = () => Tongues.RealWorld = !Tongues.RealWorld,
        });
        Player.GoTo(Site + Start, 0f, Player.Motor.Row.Rating);
        Player.Checkpoint(Site + Start, 0f);
        Player.Task = TestStations.RingTitle + ": talk to anyone. The post in the middle sets how many of their words you know.";
    }

    private Action _repaint;
    public override void _EnterTree() => Tongues.Changed += Repaint;
    public override void _ExitTree() { Tongues.Changed -= Repaint; if (Now == this) Now = null; }
    private void Repaint() => _repaint?.Invoke();

    private string Known => Level == 0 ? "no words" : Level == Elven.Groups.Length ? "every word" : string.Join(", ", Elven.Groups.Take(Level)).ToLower();
    public bool Knows(string group) => Array.IndexOf(Elven.Groups, group) < Level;

    private void Place(int i)
    {
        var (name, speaker, size, shirt, pants) = Folk[i];
        var tongue = Tongues.Of(name);
        float angle = (i - (Folk.Length - 1) / 2f) * Mathf.Tau / Folk.Length;
        var turn = new Basis(Vector3.Up, angle);
        Vector3 at = turn * new Vector3(0f, 0f, -8f);
        if (People.Count == 0) AddChild(new BlobShadows { Name = "Blobs" });
        var who = new Townsfolk { Name = name, Called = SpeakerRegistry.Get(speaker).Name, Size = size, Shirt = shirt, Pants = pants, Head = name == "Catfolk" ? Townsfolk.Cat : null, Position = at, Rotation = new(0f, angle + Mathf.Pi, 0f) };
        AddChild(who);
        People[name] = who;
        who.AddChild(new Interactable
        {
            Name = "Talk", Range = 3.2f, AnchorHeight = 1.5f * size, Prompt = () => $"Talk ({name})", Enabled = () => !IsInstanceValid(Talking),
            Act = () => Talk(name),
        });

        // What each says first, on the stone behind them
        Vector3 back = turn * new Vector3(0f, 0f, -10.4f);
        Block(back + Vector3.Up * 2f, new(3.4f, 4f, 0.4f), new(0.27f, 0.29f, 0.31f), turn);
        var page = new SubViewport { Size = new(768, 896), TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        var ink = new Control { Size = page.Size };
        ink.Draw += () => ElvenScript.DrawLines(ink, new Rect2(20f, 20f, 728f, 856f), [["hello", "friend"], ["stranger", "not", "seek"], ["gold", "below", "temple"]], Colors.White, tongue);
        page.AddChild(ink);
        if (tongue.World != null) _repaint += () => { ink.QueueRedraw(); page.RenderTargetUpdateMode = SubViewport.UpdateMode.Once; };
        AddChild(page);
        AddChild(new MeshInstance3D
        {
            Transform = new(turn, back + Vector3.Up * 2.1f + turn * new Vector3(0f, 0f, 0.21f)), Mesh = new QuadMesh { Size = new(2.9f, 3.38f) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(tongue.Tint).Darkened(0.45f), AlbedoTexture = page.GetTexture(), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
        });
    }

    public void Talk(string name)
    {
        if (IsInstanceValid(Talking) || !SystemRegistry.IsOn("dialogue")) return;
        var who = People[name];
        who.Face(Player.GlobalPosition);
        Talking = new Conversation { Player = Player, Knows = (_, group, _) => Knows(group) };
        AddChild(Talking);
        var talk = Talking;
        talk.Talk(Talks, name.ToLower(), new DialogueState(), () => talk.QueueFree(), (Folk.First(f => f.Tongue == name).Speaker, who));
    }

    private void Block(Vector3 at, Vector3 size, Color color, Basis? turn = null)
    {
        var body = new StaticBody3D { Transform = new(turn ?? Basis.Identity, at) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = BuildingModule.DeltaTextures.Paint(color) } });
        AddChild(body);
    }
}
