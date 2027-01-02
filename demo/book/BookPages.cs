using System;
using System.Collections.Generic;
using System.Linq;
using FieldBook;
using Godot;
using PaperJournal;
using ParkourMovement;
using SkillTree;

// A page or two to draw on with charcoal: the paper journal's own pages, laid into the book
public sealed class Drawing
{
    public Journal Journal { get; init; }
    public Rect2[] On { get; init; }            // where the sheets lie, in points of the spread. One after another in the journal
    public int First { get; set; }              // the journal's page on the first of them
    private TextureRect[] _sheets;
    private Control _hand;
    private bool _pad;
    private Vector2 _at;

    private const string InkShader = "shader_type canvas_item; uniform vec3 ink : source_color; void fragment() { COLOR = vec4(ink, texture(TEXTURE, UV).r * 0.94); }";

    public void Lay(Control page)
    {
        var ink = new ShaderMaterial { Shader = new Shader { Code = InkShader } };
        ink.SetShaderParameter("ink", new Color("1d1713"));
        _sheets = [.. On.Select(r => new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, MouseFilter = Control.MouseFilterEnum.Ignore, Material = ink })];
        for (int i = 0; i < On.Length; i++) { page.AddChild(_sheets[i]); (_sheets[i].Position, _sheets[i].Size) = (On[i].Position, On[i].Size); }
        page.AddChild(_hand = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _hand.Draw += () =>
        {
            _hand.DrawLine(new(5f, -7f), new(44f, -58f), new(0.08f, 0.07f, 0.06f), 15f);
            _hand.DrawLine(Vector2.Zero, new(9f, -12f), new(0.16f, 0.14f, 0.12f), 7f);
        };
        _at = On[^1].GetCenter();
    }

    private void To(int page) { if (Journal.Page != page) Journal.Turn(page - Journal.Page); }

    public void Show()
    {
        for (int i = 0; i < _sheets.Length; i++) { To(First + i); _sheets[i].Texture = Journal.Sheet.Picture; }
    }

    private void Move(Vector2 to, bool draw, bool rub, float press)
    {
        int i = Array.FindIndex(On, r => r.HasPoint(to));
        if (i < 0) { Lift(); _hand.Visible = _pad; }
        else
        {
            if (Journal.Page != First + i) { Lift(); To(First + i); }
            Vector2 on = (to - On[i].Position) / On[i].Size * new Vector2(SketchPage.Wide, SketchPage.High);
            Journal.MoveTo(on, draw, rub, press);
            Journal.Sheet.Show();
            _hand.Visible = true;
        }
        _hand.Position = _at = to;
    }

    public void Lift() => Journal.MoveTo(Journal.Hand, false, false);
    public void Undo() { Journal.Undo(); Journal.Sheet.Show(); }
    public void Save() { Lift(); Journal.SaveAll(); _hand.Visible = false; }

    public bool Hear(InputEvent e)
    {
        if (e is InputEventJoypadMotion or InputEventJoypadButton) _pad = true;
        if (e is InputEventMouseMotion move)
        {
            _pad = false;
            Move(move.Position, move.ButtonMask.HasFlag(MouseButtonMask.Left), move.ButtonMask.HasFlag(MouseButtonMask.Right), move.Pressure > 0f ? move.Pressure : 0.75f);
            return true;
        }
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } click)
        {
            _pad = false;
            bool on = On.Any(r => r.HasPoint(click.Position));
            Move(click.Position, click.Pressed && click.ButtonIndex == MouseButton.Left, click.Pressed && click.ButtonIndex == MouseButton.Right, 0.75f);
            return on;
        }
        if (e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.Z } or InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.X }) { Undo(); return true; }
        return false;
    }

    // The stick moves the hand, slower with the charcoal down
    public void Tick(float dt)
    {
        if (!_pad) return;
        Vector2 stick = new(Input.GetJoyAxis(0, JoyAxis.LeftX), Input.GetJoyAxis(0, JoyAxis.LeftY));
        float draw = Input.GetJoyAxis(0, JoyAxis.TriggerRight), rub = Input.GetJoyAxis(0, JoyAxis.TriggerLeft), push = Mathf.Clamp((stick.Length() - 0.12f) / 0.88f, 0f, 1f);
        if (push <= 0f && draw < 0.15f && rub < 0.15f) { if (_hand.Visible) Lift(); return; }
        Vector2 go = push > 0f ? stick.Normalized() * push * push * Journal.HandSpeed * (draw > 0.15f ? 0.7f : 1f) * dt : Vector2.Zero;
        Move((_at + go).Clamp(On[0].Position + Vector2.One, On[^1].End - Vector2.One), draw > 0.15f, rub > 0.15f, Mathf.Lerp(0.45f, 0.95f, draw));
    }
}

public partial class JournalPage : Leaf
{
    public DemoPlayer Player { get; init; }
    public override string Tab => "Journal";
    public override string Title => "";
    public override (string, string)[] Keys => [("draw", "Draw"), ("rub", "Rub out"), ("undo", "Undo"), ("pages", "Turn page"), ("tabs", "Tabs"), ("back", "Close")];
    public Drawing Drawing { get; private set; }
    public int Spread { get; private set; }
    private Journal _own;

    private const float SheetWide = 830f, SheetHigh = SheetWide * SketchPage.High / SketchPage.Wide;

    public override void _Ready()
    {
        // The open world has the same book: its pages are these
        AddChild(_own = new Journal { Name = "Sheets" });
        Drawing = new Drawing { Journal = _own, On = [new(106f, Top + 210f, SheetWide, SheetHigh), new(1110f, Top + 210f, SheetWide, SheetHigh)] };
        Drawing.Lay(this);
    }

    protected override void Changed() { Drawing.First = Spread * 2; Drawing.Show(); }

    private void Turn(int by)
    {
        int to = Mathf.Clamp(Spread + by, 0, Journal.Pages / 2 - 1);
        if (to != Spread) Reader.Flip(() => { Spread = to; Refill(); }, by > 0);
    }

    public override bool Hear(InputEvent e)
    {
        if (e.IsActionPressed("ui_right") && e is not InputEventJoypadMotion || e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.D } or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }) { Turn(1); return true; }
        if (e.IsActionPressed("ui_left") && e is not InputEventJoypadMotion || e is InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.A } or InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }) { Turn(-1); return true; }
        return Drawing.Hear(e);
    }

    public override void Tick(float dt) => Drawing.Tick(dt);
    public override void Closing() => Drawing.Save();

    protected override void DrawRight()
    {
        for (int i = 0; i < 2; i++) Write(Ink.Note, i == 0 ? Left : Right, 940f, $"{Spread * 2 + i + 1}", 40, Ink.Faded, 790f, HorizontalAlignment.Center);
        if (Spread == 0 && Drawing.Journal.Sheet.Empty) Tell(Left, 92f, "Blank, and yours. Nothing here is drawn for you.", Ink.Note, 44, Ink.Faded);
    }
}

// The training grounds have a survey, and it takes you to any part of them. Everywhere else the map is what the player draws
public partial class MapPage : Leaf
{
    public DemoPlayer Player { get; init; }
    public override string Tab => "Map";
    public bool Surveyed { get; private set; } = true;
    public override string Title => Surveyed ? "Training grounds" : Place;
    public override (string, string)[] Keys => Surveyed ? [("accept", "Go there"), ("tabs", "Tabs"), ("back", "Close")] : [("draw", "Draw"), ("rub", "Rub out"), ("undo", "Undo"), ("tabs", "Tabs"), ("back", "Close")];

    private const float Half = 44f, Grid = 30f;         // metres from the middle of the survey's sheet to its edge, and how far apart the middles are
    private static readonly Rect2 On = new(Right - 10f, Top + 70f, 850f, 940f);
    private string Place => OpenWorld.Now != null ? "The river town" : SunkenTemple.Now != null ? "The sunken temple" : SpeakersRing.Now != null ? "The speakers' ring" : Chapter is { Now: >= Chapter1.Phase.Floor1 } ? "The temple" : "The way to the temple";
    private Chapter1 Chapter => Player.GetParent().GetNodeOrNull<Chapter1>("Chapter1");
    private readonly Dictionary<string, Drawing> _drawn = [];
    private readonly Dictionary<string, Control> _sheets = [];
    private (Rect2 On, bool Tall)[] _blocks;
    private Drawing Drawing => Surveyed ? null : _drawn.GetValueOrDefault(Place);

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);

    protected override IEnumerable<Row> Fill()
    {
        Surveyed = Chapter == null && OpenWorld.Now == null && SunkenTemple.Now == null && SpeakersRing.Now == null;
        if (!Surveyed) return [];
        return TestStations.All.Select((s, i) => new Row(s.Title, $"{s.Rating}", Of: i)).Prepend(new Row("Where to", "agility", Heading: true));
    }

    protected override void Changed()
    {
        foreach (var (name, sheet) in _sheets) sheet.Visible = !Surveyed && name == Place;
        if (Surveyed) return;
        if (!_drawn.TryGetValue(Place, out var drawing))
        {
            var sheet = new Control { MouseFilter = MouseFilterEnum.Ignore };
            AddChild(sheet);
            _sheets[Place] = sheet;
            var journal = new Journal { Folder = "user://maps/" + Place.ToLowerInvariant().Replace(' ', '-').Replace("'", "") };
            sheet.AddChild(journal);
            _drawn[Place] = drawing = new Drawing { Journal = journal, On = [new(1110f, Top + 210f, 830f, 830f * SketchPage.High / SketchPage.Wide)] };
            drawing.Lay(sheet);
        }
        drawing.Show();
    }

    public override bool Hear(InputEvent e) => Drawing is { } drawing ? drawing.Hear(e) : Near(e) || base.Hear(e);
    public override void Tick(float dt) => Drawing?.Tick(dt);
    public override void Closing() => Drawing?.Save();

    protected override void Pick(Row row)
    {
        int to = (int)row.Of;
        Reader.Close(() => Player.GetParent().GetNode<TestStations>("Stations").Go(to));
    }

    private Vector2 Middle => Picked?.Of is int i ? (Flat(TestStations.All[i].Position) / Grid).Round() * Grid : Vector2.Zero;
    private Vector2 AtSheet(Vector2 world) => On.GetCenter() + (world - Middle) * (On.Size.X * 0.5f / Half);

    // A click on the survey picks the nearest station, and another goes there
    private bool Near(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click || !On.HasPoint(click.Position)) return false;
        int near = Enumerable.Range(0, TestStations.All.Length).MinBy(i => AtSheet(Flat(TestStations.All[i].Position)).DistanceSquaredTo(click.Position));
        if (click.DoubleClick && Picked?.Of is int) Pick(Picked); else Go(near + 1);
        return true;
    }

    protected override void DrawRight()
    {
        if (!Surveyed)
        {
            Tell(Left, FirstRow, "Nobody has made a map of this place. Draw your own on the page beside this one, and it stays here.", Ink.Note, 44, Ink.Faded, 740f);
            return;
        }
        _blocks ??= [.. Player.GetParent().GetNode("Course").GetChildren().OfType<Node3D>().Select(n => n.Transform * RandomCourse.Bounds(n)).Where(b => b.Size.X is > 0.2f and < 60f && b.Size.Z is > 0.2f and < 60f).Select(b => (new Rect2(b.Position.X, b.Position.Z, b.Size.X, b.Size.Z), b.Size.Y > 1f))];
        var random = new Random(3);
        float Shake() => random.NextSingle() * 2.4f - 1.2f;
        foreach (var (block, tall) in _blocks)
        {
            Vector2 a = AtSheet(block.Position), b = AtSheet(block.End);
            if (!On.HasPoint(a) || !On.HasPoint(b)) continue;
            float w = b.X - a.X, h = b.Y - a.Y;
            if (tall) for (float d = 7f; d < w + h; d += 7f) DrawLine(new(a.X + Mathf.Min(d, w), a.Y + Mathf.Max(0f, d - w)), new(a.X + Mathf.Max(0f, d - h), a.Y + Mathf.Min(d, h)), Ink.Dark with { A = 0.5f }, 1.5f, true);
            Vector2[] c = [a, new(b.X, a.Y), b, new(a.X, b.Y)];
            for (int i = 0; i < 4; i++) DrawLine(c[i] + new Vector2(Shake(), Shake()), c[(i + 1) % 4] + new Vector2(Shake(), Shake()), Ink.Dark, 2.4f, true);
        }
        int picked = Picked?.Of is int p ? p : -1;
        for (int i = 0; i < TestStations.All.Length; i++) if (i != picked) Cross(AtSheet(Flat(TestStations.All[i].Position)), Ink.Faded, 6f, 3f);
        if (picked >= 0)
        {
            Vector2 at = AtSheet(Flat(TestStations.All[picked].Position));
            DrawCircle(at, 30f, Ink.Amber with { A = 0.6f });
            Cross(at, Ink.Rust, 10f, 5f);
            string name = TestStations.All[picked].Title;
            DrawString(Ink.Note, new(Mathf.Min(at.X + 30f, On.End.X - Ink.Note.GetStringSize(name, fontSize: 40).X), at.Y - 16f), name, fontSize: 40, modulate: Ink.Dark);
            Tell(Left, 980f, MoveList.Fill(TestStations.All[picked].Hint, Reader.Pad), Ink.Note, 36, Ink.Faded, 790f);
        }
        Vector2 me = AtSheet(Flat(Player.GlobalPosition));
        if (!On.HasPoint(me)) return;
        DrawArc(me, 13f, 0f, Mathf.Tau, 24, Ink.Rust, 4f, true);
        DrawCircle(me, 4f, Ink.Rust);
        DrawString(Ink.Note, me + new Vector2(20f, 34f), "I am here", fontSize: 36, modulate: Ink.Rust);
    }

    private void Cross(Vector2 at, Color color, float size, float width)
    {
        if (!On.HasPoint(at)) return;
        DrawLine(at - new Vector2(size, size), at + new Vector2(size, size), color, width, true);
        DrawLine(at - new Vector2(size, -size), at + new Vector2(size, -size), color, width, true);
    }
}

public partial class TasksPage : Leaf
{
    public DemoPlayer Player { get; init; }
    public override string Tab => "Tasks";
    public override (string, string)[] Keys => [("tabs", "Tabs"), ("back", "Close")];
    private TextureRect _sketch;

    public override void _Ready() => _sketch = Sketch(new(Right - 10f, 120f, 830f, 450f));

    protected override IEnumerable<Row> Fill()
    {
        string group = null;
        foreach (var quest in QuestLog.Of(Player))
        {
            if (quest.Group != group) yield return new(group = quest.Group, Heading: true);
            yield return new(quest.Title, Done: quest.Done, Of: quest.Title);
        }
    }

    private QuestLog.Quest Now => QuestLog.Of(Player).Find(q => q.Title == Picked?.Text);
    protected override void Changed() => _sketch.Texture = Now?.Picture is { } picture ? GD.Load<Texture2D>(picture) : null;

    protected override void DrawRight()
    {
        if (Now is not { } quest) { Tell(Left, FirstRow, "Nothing is asked of you yet. What people want from you is written down here.", Ink.Note, 44, Ink.Faded, 740f); return; }
        Write(Ink.Title, Right, 92f, quest.Title, 76, Ink.Dark, 860f);
        float y = quest.Picture != null ? 628f : FirstRow;
        y += Tell(Right, y, MoveList.Fill(quest.Story, Reader.Pad), Ink.Note, 42, Ink.Dark) + 24f;
        foreach (var step in quest.Steps) { Tick(Right, y, step.Text, step.Done); y += 56f; }
    }
}

public partial class CodexPage : Leaf
{
    public CodexWatch Seen { get; init; }
    public override string Tab => "Codex";
    public override (string, string)[] Keys => [("tabs", "Tabs"), ("back", "Close")];

    protected override IEnumerable<Row> Fill()
    {
        foreach (string group in Codex.Groups)
        {
            var all = Codex.All.Where(e => e.Group == group).ToArray();
            var known = all.Where(Seen.Has).ToArray();
            yield return new(group, known.Length == all.Length ? "" : $"{known.Length} of {all.Length}", Heading: true);
            foreach (var entry in known) yield return new(entry.Name, Seen.Fresh.Contains(entry.Id) ? "new" : "", Of: entry);
        }
    }

    protected override void Changed() { if (Picked?.Of is Codex.Entry entry) Seen.Fresh.Remove(entry.Id); }

    protected override void DrawRight()
    {
        if (Picked?.Of is not Codex.Entry entry) return;
        Write(Ink.Title, Right, 92f, entry.Name, 76, Ink.Dark, 860f);
        Write(Ink.Note, Right, 150f, entry.Group, 40, Ink.Faded);
        Tell(Right, 232f, MoveList.Fill(entry.Text, Reader.Pad), Ink.Plain, 42, Ink.Dark, 790f);
    }
}

// What is carried. Packing is done in the pack itself
public partial class PackPage : Leaf
{
    public DemoPlayer Player { get; init; }
    public override string Tab => "Inventory";
    public override (string, string)[] Keys => Player.HasPack ? [("accept", "Open the pack"), ("tabs", "Tabs"), ("back", "Close")] : [("tabs", "Tabs"), ("back", "Close")];

    protected override IEnumerable<Row> Fill()
    {
        if (!Player.HasPack) yield break;
        if (Player.Suit != null || Player.Helmet != null) yield return new("Worn", Heading: true);
        foreach (var worn in new[] { Player.Helmet, Player.Suit }) if (worn != null) yield return new(worn.Name, Of: worn);
        foreach (var place in Player.Pack.All.Select(l => (Kind: PackKind.Named(l.Id), Place: Player.PlaceAt(l.At))).Where(i => i.Kind != null).GroupBy(i => i.Place?.Name ?? "Pack"))
        {
            yield return new(place.Key, Heading: true);
            foreach (var (kind, _) in place) yield return new(kind.Name, Of: kind);
        }
    }

    protected override void Pick(Row row) { if (Player.HasPack) Reader.Close(() => PackScreen.Open(Player)); }

    protected override void DrawRight()
    {
        if (Picked?.Of is not PackKind kind) { Tell(Left, FirstRow, "Nothing in it. What you pick up is listed here.", Ink.Note, 44, Ink.Faded, 740f); return; }
        Write(Ink.Title, Right, 92f, kind.Name, 76, Ink.Dark, 860f);
        float y = FirstRow + Tell(Right, FirstRow, kind.Note, Ink.Plain, 42, Ink.Dark, 790f) + 30f;
        if (Player.Compared(kind) is { Length: > 0 } said) Tell(Right, y, said, Ink.Note, 42, Ink.Faded, 790f);
        Stroke(new(Right, 880f), new(Right + 790f, 878f), Ink.Dark, 2.5f);
        Tell(Right, 930f, Player.Supplies, Ink.Plain, 36, Ink.Dark, 790f);
    }
}

// What has been learned. The learning itself is done on the tree
public partial class SkillsPage : Leaf
{
    public DemoPlayer Player { get; init; }
    public override string Tab => "Skill tree";
    public override (string, string)[] Keys => [("accept", "Open the skill tree"), ("tabs", "Tabs"), ("back", "Close")];

    protected override IEnumerable<Row> Fill()
    {
        if (Player.Learning?.State is not { } state) { yield return new("The skill tree", Of: "tree"); yield break; }
        yield return new("Learned", state.Points > 0 ? $"{state.Points} to spend" : "", Heading: true);
        foreach (var node in state.Owned.Select(SkillTreeData.Node).Where(n => n != null)) yield return new(node.Name, node.Discipline, Of: node);
        if (state.Owned.Count == 0) yield return new("Nothing yet", Of: "tree");
    }

    protected override void Pick(Row row) => Reader.Close(() => SkillTreeScreen.Open(Player));

    protected override void DrawRight()
    {
        if (Picked?.Of is not NodeDef node)
        {
            Write(Ink.Title, Right, 92f, "The skill tree", 76, Ink.Dark);
            Tell(Right, FirstRow, Player.Learning == null ? "Here in the training grounds everything on it is open. In the story you start with nothing and learn as you go." : "Skills are learned on the tree, with the points that milestones give.", Ink.Plain, 42, Ink.Dark, 790f);
            return;
        }
        Write(Ink.Title, Right, 92f, node.Name, 76, Ink.Dark, 860f);
        Write(Ink.Note, Right, 150f, node.Discipline, 40, Ink.Faded);
        Tell(Right, 232f, MoveList.Fill(node.Text, Reader.Pad), Ink.Plain, 42, Ink.Dark, 790f);
    }
}
