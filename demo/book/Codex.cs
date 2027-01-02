using System;
using System.Collections.Generic;
using System.Linq;
using FieldBook;
using Godot;
using ParkourClasses;
using ParkourMovement;

// What the player has met, written down once they meet it. A new thing is one line here
public static class Codex
{
    public static readonly string[] Groups = ["Lessons", "Places", "People", "Creatures", "Languages"];

    // Met is asked about once a second while the game runs. Null is known from the start
    public sealed record Entry(string Group, string Name, string Text, Func<DemoPlayer, bool> Met = null)
    {
        public string Id => $"{Group}/{Name}";
    }

    private static bool Near(DemoPlayer p, Node3D at, float far) => at != null && GodotObject.IsInstanceValid(at) && at.IsInsideTree() && at.IsVisibleInTree() && at.GlobalPosition.DistanceTo(p.GlobalPosition) < far;
    private static Func<DemoPlayer, bool> Person(string called) => p => Townsfolk.All.Any(t => t.Called == called && Near(p, t, 7f));
    private static Chapter1 Chapter(DemoPlayer p) => p.GetParent()?.GetNodeOrNull<Chapter1>("Chapter1");
    private static DelveIntro Intro(DemoPlayer p) => p.GetParent()?.GetNodeOrNull<DelveIntro>("DelveIntro");
    private static Func<DemoPlayer, bool> Kind(string kind) => p => p.GetTree().GetNodesInGroup(Combatant.Group).OfType<Combatant>().Any(c => c.Body is ClassEnemy foe && foe.Kind == kind && Near(p, foe, 18f));

    public static readonly Entry[] All =
    [
        new("Lessons", "Steering a blade", "Hold {sword_steer} and move {look_up} to the side the cut should come from. {sword_strike} swings from there, and in the middle it thrusts. Keep it down for a slower, harder swing."),
        new("Lessons", "Drawing and locking on", "{shared_lock} draws your weapon and locks on to whoever you look at."),
        new("Lessons", "Ways of moving", "{freerun} changes how you move. In Default you vault by yourself. In Parkour every move is yours to make."),
        new("Lessons", "Sliding", "Run, then {slide}. It goes under bars and low walls, and into a roll off a high edge."),
        new("Lessons", "Talking and using", "{interact} talks to people, picks things up, opens doors and reads books. Nothing is used with the attack button."),
        new("Lessons", "Light", "Dungeons and nights outside a town are dark. With a torch in hand you see, and are seen from further off."),
        new("Lessons", "Riposte", "Knock a cut away by moving your blade into it. A blow you begin within a second of that hits a quarter harder, and a blade that is only held in its way does not stop it."),
        new("Lessons", "Flow", "A cut from a different side than your last, begun soon after that one lands, hits a tenth harder, and up to three tenths. From the same side again it starts over. A thrust in between does not end it."),
        new("Lessons", "Armor", "An edge does little to plate. A point gets in under the arm, between helmet and collar, and through the slit of a closed helmet. A mace or a hammer is felt through all of it. A closed helmet narrows what its wearer notices: come from the side."),
        new("Lessons", "Keeping your gear", "Edges go dull and armor wears, a little at a time. A grindstone, a seat by a camp fire or a night in a bed puts it right. Once a week you get hungry, and stamina comes back slower until you eat or drink."),
        new("Lessons", "Blood and dirt", "Bloodied or muddy, people step back from you and deal harder. Water takes it off."),

        new("Places", "The market street", "Stalls up to the door of The Last Coin. The one with the red awning sells weapons, to anyone.", p => Intro(p) is { ClimbOnly: false }),
        new("Places", "The Last Coin", "The tavern at the end of the street. Ask at the bar, but not too loud.", p => Intro(p) is { ClimbOnly: false, Now: >= DelveIntro.Beat.WaveOne }),
        new("Places", "The temple past the old road", "Something in it hums. Nobody the Dealmaker has sent has come back up.", p => Intro(p) is { Now: >= DelveIntro.Beat.Climb } || Chapter(p) is { Now: >= Chapter1.Phase.Floor1 }),
        new("Places", "The scythe gallery", "Past the broken causeway. The blades keep time, so watch one go by before you follow it.", p => Chapter(p) is { Now: >= Chapter1.Phase.Floor2 }),
        new("Places", "The river town", "A town, a river and a cliff. A horse and a rowboat wait outside it, and a ferry crosses by itself.", _ => OpenWorld.Now != null),
        new("Places", "The Long Way Up", "A coffee shop. Its keeper went down into the dark for thirty years, and coming back up was the only part they liked. The boiler is out of a wrecked steam wagon.", p => OpenWorld.Now is { } world && Near(p, world.Coffee, 9f)),
        new("Places", "The sunken temple", "It went under before the guide's grandmother was born. The only way out is through it. When your sight closes in, find air.", _ => SunkenTemple.Now != null),

        new("People", "Weapon seller", "Sells from under the red awning. Looking is free.", Person("Weapon seller")),
        new("People", "Barkeeper", "Keeps the bar of The Last Coin, and prefers that it is settled outside.", Person("Barkeeper")),
        new("People", "The Dealmaker", "Lends what you need and keeps what he sent you for. He doesn't regret many deals.", Person("The Dealmaker")),
        new("People", DelveIntro.BossName, "When the Dealmaker regretted a deal, he broke it. His hammer sticks in wood: stand by a post when it goes up, then get away.", p => Intro(p) is { Now: >= DelveIntro.Beat.BossEntry, ClimbOnly: false }),
        new("People", "Island teacher", "Sits at the corner table of the tavern and teaches a language to whoever asks.", Person("Island teacher")),
        new("People", "Coffee maker", "Runs the Long Way Up. Sit down with the coffee: it does more for you that way.", Person("Coffee maker")),
        new("People", "Vehicle dealer", "A steam jeep, a steam wagon and a steam motorcycle, all running, all yours to borrow.", Person("Vehicle dealer")),

        .. EnemyType.All.Select(t => new Entry("Creatures", t.Name, $"Strong against {t.Strong}.\nWeak to {t.Weak}.", Kind(t.Name))),
        new("Creatures", "The guardian", "A stone giant that sleeps over what hums. It is climbed, not fought: hold still when it shakes.", p => Near(p, Chapter(p)?.Guardian, 40f)),
        new("Creatures", "Mermaids", "The sisters who live in the sunken temple. They won't harm you, and one of them shows the way.", _ => SunkenTemple.Now != null),
        new("Creatures", "The shark", "Sleeps in its den until somebody swims past. Faster than a plain stroke and slower than a hard kick. A blow sends it off for a moment.", p => SunkenTemple.Now?.FindChildren("*", "CharacterBody3D", true, false).OfType<Shark>().Any(s => Near(p, s, 25f)) == true),

        .. Tongues.All.Select(t => new Entry("Languages", t.Name, $"Its writing: {char.ToLower(t.Look[0])}{t.Look[1..]}.\nEvery word you learn is understood from then on, in speech and in books.", p => SpeakersRing.Now != null || p.Learning?.State.Taught.Contains(t.Name) == true)),
    ];
}

// Notices what the player comes across, and remembers it between games
public partial class CodexWatch : Node
{
    public static string Path = "user://codex.json";
    public DemoPlayer Player { get; init; }
    public HashSet<string> Known { get; } = [];
    public HashSet<string> Fresh { get; } = [];         // not read yet
    public event Action<Codex.Entry> Met;

    private int _next;
    private float _wait;

    public override void _Ready()
    {
        if (!FileAccess.FileExists(Path)) return;
        if (Json.ParseString(FileAccess.GetFileAsString(Path)).Obj is Godot.Collections.Array ids) foreach (var id in ids) Known.Add(id.AsString());
    }

    public bool Has(Codex.Entry entry) => entry.Met == null || Known.Contains(entry.Id);

    // One entry at a time: nobody minds whether it takes a second
    public override void _Process(double delta)
    {
        if ((_wait -= (float)delta) > 0f) return;
        _wait = 1f / Codex.All.Length;
        Look(Codex.All[_next = (_next + 1) % Codex.All.Length]);
    }

    public void LookAll() { foreach (var entry in Codex.All) Look(entry); }

    private void Look(Codex.Entry entry)
    {
        if (Has(entry) || !Player.IsInsideTree() || !entry.Met(Player)) return;
        Known.Add(entry.Id);
        Fresh.Add(entry.Id);
        using var file = FileAccess.Open(Path, FileAccess.ModeFlags.Write);
        file?.StoreString(Json.Stringify(new Godot.Collections.Array<string>(Known)));
        Met?.Invoke(entry);
    }
}
