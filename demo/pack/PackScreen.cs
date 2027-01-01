using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// The pack, open: the grid, and beside it the character, who armor is dropped on to wear it (PackFigure). Things are lifted, turned and laid
// down again with the pad or the keys, or dragged with the mouse. Opened from the pause menu, and the game waits.
public partial class PackScreen : CanvasLayer
{
    public DemoPlayer Player { get; init; }
    public PackView View { get; private set; }

    private bool _wasPaused, _leaving;
    private Input.MouseModeEnum _mouse;

    public static PackScreen Open(DemoPlayer player)
    {
        var root = player.GetTree().Root;
        if (root.GetNodeOrNull<PackScreen>("PackScreen") is { } on) return on;
        var screen = new PackScreen { Name = "PackScreen", Player = player, Layer = 60, ProcessMode = ProcessModeEnum.Always };
        root.AddChild(screen);
        return screen;
    }

    public override void _Ready()
    {
        PauseMenu.UsePad();
        (_wasPaused, _mouse) = (GetTree().Paused, Input.MouseMode);
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var back = new ColorRect { Color = new(0.05f, 0.06f, 0.08f, 0.96f), MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var figure = new PackFigure { Name = "Figure", Player = Player };
        AddChild(figure);
        AddChild(View = new PackView { Name = "View", Player = Player, Figure = figure });
        View.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
    }

    // On letting go, so the game doesn't take the press
    public override void _Process(double delta)
    {
        if (_leaving && !Input.IsActionPressed("ui_cancel") && !Input.IsActionPressed("ui_accept") && !Input.IsActionPressed("pause")) QueueFree();
    }

    public override void _Input(InputEvent e)
    {
        if (_leaving) return;
        bool Key(Key key) => e is InputEventKey { Pressed: true, Echo: false } k && k.PhysicalKeycode == key;
        bool Pad(JoyButton button) => e is InputEventJoypadButton { Pressed: true } b && b.ButtonIndex == button;
        if (e.IsActionPressed("ui_cancel") || e.IsActionPressed("pause")) { if (!View.LetGo()) _leaving = true; }
        else if (e.IsActionPressed("ui_accept")) View.Use();
        else if (Key(Godot.Key.R) || Pad(JoyButton.X)) View.TurnOrReturn();
        else if (Key(Godot.Key.F) || Pad(JoyButton.Y)) { if (View.Pitch()) _leaving = true; else View.Wear(); }
        else if (Key(Godot.Key.T) || Pad(JoyButton.RightShoulder)) View.Tidy();
        else return;
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree() => (GetTree().Paused, Input.MouseMode) = (_wasPaused, _mouse);
}

public partial class PackView : Control
{
    // The cursor's squares: the grid's own, and to the left of it, at x = -1, the character: the head (the top row) and the body
    private const int HeadRows = 1;

    public DemoPlayer Player { get; init; }
    public PackFigure Figure { get; init; }
    public Vector2I Cursor { get; private set; }
    public PackKind Lifted { get; private set; }
    public bool Turned { get; private set; }

    private readonly Dictionary<string, Texture2D> _pictures = new();
    private Vector2I _pushed;
    private float _again;
    private string _said = "";
    private Vector2I _grip, _pressed;       // the square of it the mouse has hold of, and where the button went down
    private Vector2? _loose;                // the mouse, while it holds something over neither the grid nor the character

    private float Square => Mathf.Min(Size.X * 0.052f, Size.Y * 0.07f);
    private Vector2 Corner => new(Size.X * 0.5f - Square * 3.8f, Size.Y * 0.14f);
    private Rect2 Stage => new(Corner - new Vector2(Square * 4.4f, 0f), new(Square * 4f, Square * 8f));
    private Rect2 HeadBox => new(Stage.Position, new(Stage.Size.X, Stage.Size.Y * 0.23f));
    private Rect2 BodyBox => new(Stage.Position + Vector2.Down * HeadBox.Size.Y, Stage.Size - Vector2.Down * HeadBox.Size.Y);
    private Rect2 Box(Rect2I area) => new(Corner + (Vector2)area.Position * Square, (Vector2)area.Size * Square);

    // On the screen, for a square of either
    public Vector2 Middle(Vector2I square) => (square.X < 0 ? (square.Y < HeadRows ? HeadBox : BodyBox) : Box(new(square, Vector2I.One))).GetCenter();

    private PackKind Under => Cursor.X < 0 ? (Cursor.Y < HeadRows ? Player.Helmet : Player.Suit) : PackKind.Named(Player.ItemAt(Cursor)?.Id);

    // Where the held thing would lie. In a slot it takes the slot, turned if that is how it goes in
    private PackGrid.Laid Held
    {
        get
        {
            if (Player.PlaceAt(Cursor) is not { Slot: true } slot) return new(Lifted.Id, Cursor, Lifted.Size, Turned);
            var upright = new PackGrid.Laid(Lifted.Id, slot.At.Position, Lifted.Size, false);
            return slot.At.Encloses(upright.Area) ? upright : upright with { Turned = true };
        }
    }

    public override void _Ready()
    {
        foreach (var kinds in new[] { PackKind.Weapons, PackKind.Armors, PackKind.Orbs, PackKind.Tents })
            foreach (var kind in kinds) if (Player.Has(kind.Id)) _pictures[kind.Id] = Picture(kind);
    }

    // The model by itself, from the side it is known by, filling as many squares as it takes
    private Texture2D Picture(PackKind kind)
    {
        var room = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, Size = kind.Size * 96, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        AddChild(room);
        var model = kind.Model();
        room.AddChild(model);
        var around = PackKind.Around(model);
        // A blade is thin in X and wide in Z; a pair stands side by side in X, as do armor's sleeves
        bool front = kind.Armor != null || around.Size.X > around.Size.Z;
        float across = front ? around.Size.X : around.Size.Z;
        Vector3 way = front ? Vector3.Back : Vector3.Right, middle = around.GetCenter();
        room.AddChild(new WorldEnvironment { Environment = new() { BackgroundMode = Environment.BGMode.Color, BackgroundColor = new(0f, 0f, 0f, 0f), AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = new(0.85f, 0.9f, 1f), AmbientLightEnergy = 0.9f } });
        var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = Mathf.Max(around.Size.Y, across * kind.Size.Y / kind.Size.X) * 1.12f };
        room.AddChild(camera);
        camera.LookAtFromPosition(middle + way * 5f, middle);
        var sun = new DirectionalLight3D { LightEnergy = 1.4f };
        room.AddChild(sun);
        sun.LookAtFromPosition(way * 2f + new Vector3(1f, 2f, 1f), Vector3.Zero);
        return room.GetTexture();
    }

    // Lifts what is here, or lays down what is held
    public void Use()
    {
        if (Lifted == null)
        {
            if (Under is not { } kind) return;
            (Lifted, Turned) = (kind, Player.Pack.Find(kind.Id)?.Turned ?? false);
            if (Player.Pack.Find(kind.Id) is { } at) Cursor = at.At;
            Say("pick", "");
            return;
        }
        bool worn = Worn(Lifted);
        bool done = Changing(() => Cursor.X < 0 ? Lifted.Armor != null && (worn || Player.PutOn(Lifted)) : worn ? Player.TakeOff(Lifted, Held) : Player.Move(Held));
        if (done) Lifted = null;
        Say(done ? "change" : "back", done ? "" : Cursor.X < 0 ? Lifted.Armor == null ? "That can't be worn" : "No room in the pack to change" : "It doesn't fit there");
    }

    // Held, it is turned on its side. Otherwise what is here goes back to its rack
    public void TurnOrReturn()
    {
        if (Lifted != null) { (Turned, _grip) = (!Turned, Vector2I.Zero); Clamp(); Say("change", ""); }
        else if (Under is { } kind) { Changing(() => Player.Discard(kind.Id)); Say("change", $"{kind.Name}: back on its rack"); }
    }

    public void Tidy()
    {
        if (Lifted != null) return;
        Player.Tidy();
        Say("change", "Tidied: the largest first");
    }

    public void Wear()
    {
        if (Lifted != null || Under is not { Armor: not null } kind) return;
        bool on = Worn(kind), done = Changing(() => on ? Player.TakeOff(kind) : Player.PutOn(kind));
        Say(done ? "change" : "back", done ? $"{kind.Name} {(on ? "taken off" : "put on")}" : "No room in the pack to change");
    }

    // Out of the pack and in front of the player, to choose where it goes. True when the pack is to close for it
    public bool Pitch()
    {
        if (Lifted != null || Under is not { Tent: { } tent }) return false;
        string why = OpenWorld.Now is { } world ? world.Camp.Begin(tent) : "There is nowhere to pitch it here";
        if (why != null) Say("back", why);
        return why == null;
    }

    private bool Worn(PackKind kind) => Player.Suit == kind || Player.Helmet == kind;

    // The character shows off whatever this puts on or takes off
    private bool Changing(System.Func<bool> act)
    {
        var was = (Player.Suit, Player.Helmet);
        bool done = act();
        if (Player.Suit != was.Suit) Figure.Present(false);
        else if (Player.Helmet != was.Helmet) Figure.Present(true);
        return done;
    }

    // True when something was held, which is now back where it was
    public bool LetGo()
    {
        if (Lifted == null) return false;
        (Lifted, _grip, _loose) = (null, Vector2I.Zero, null);
        Say("back", "");
        return true;
    }

    // Every square there is something to put on
    private IEnumerable<Vector2I> Squares()
    {
        foreach (var place in Player.Places)
            for (int y = place.At.Position.Y; y < place.At.End.Y; y++)
                for (int x = place.At.Position.X; x < place.At.End.X; x++) yield return new(x, y);
    }

    // To the nearest square that way, off the whole of what is under the cursor. Left of them all is the character
    public void Step(Vector2I way)
    {
        (_grip, _loose) = (Vector2I.Zero, null);
        if (Cursor.X < 0 && way.Y != 0) Cursor = new(-1, way.Y > 0 ? HeadRows : 0);
        else
        {
            var from = Cursor.X < 0 ? new Vector2I(-1, Cursor.Y < HeadRows ? 0 : 3) : Cursor;
            var here = Lifted == null ? Under : null;
            var slot = Cursor.X >= 0 && Player.PlaceAt(Cursor) is { Slot: true } on ? on : null;
            var next = Squares().Where(q => Along(q - from) > 0 && (here == null || Player.ItemAt(q)?.Id != here.Id) && slot?.At.HasPoint(q) != true && Clamped(q) != Cursor)
                .OrderBy(q => Along(q - from) + 3 * Mathf.Abs((q - from).X * way.Y - (q - from).Y * way.X)).Select(q => (Vector2I?)q).FirstOrDefault();
            if (next is { } to) Cursor = to;
            else if (way.X < 0) Cursor = new(-1, Cursor.Y < 3 ? 0 : HeadRows);
        }
        Clamp();
        Say("move", "");
        int Along(Vector2I off) => off.X * way.X + off.Y * way.Y;
    }

    // Held in a grid, the whole of it stays inside
    private Vector2I Clamped(Vector2I square)
    {
        if (square.X < 0 || Lifted == null || Player.PlaceAt(square) is not { Slot: false } place) return square;
        var most = place.At.End - (Turned ? new Vector2I(Lifted.Size.Y, Lifted.Size.X) : Lifted.Size);
        return new(Mathf.Max(place.At.Position.X, Mathf.Min(square.X, most.X)), Mathf.Max(place.At.Position.Y, Mathf.Min(square.Y, most.Y)));
    }

    private void Clamp() => Cursor = Clamped(Cursor);

    private void Say(string sound, string text)
    {
        _said = text;
        MenuSounds.Play(this, sound);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        (Figure.Position, Figure.Size) = (Stage.Position, Stage.Size);
        // As it would look on: armor that is held, and what is taken off for it, or armor pointed at
        bool over = Cursor.X < 0 && _loose == null;
        Figure.Show(over || !Worn(Lifted) ? (Lifted ?? Under)?.Armor : null, over ? Lifted?.Armor : null, Lifted);
        Vector2I way = new((Input.IsActionPressed("ui_right") ? 1 : 0) - (Input.IsActionPressed("ui_left") ? 1 : 0), (Input.IsActionPressed("ui_down") ? 1 : 0) - (Input.IsActionPressed("ui_up") ? 1 : 0));
        if (way.X != 0) way.Y = 0;
        bool fresh = way != _pushed;
        _pushed = way;
        if (way == Vector2I.Zero || (!fresh && (_again -= (float)delta) > 0f)) return;
        _again = fresh ? 0.35f : 0.11f;
        Step(way);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouse mouse) return;
        var at = (Vector2I)((mouse.Position - Corner) / Square).Floor();
        Vector2I? spot = HeadBox.HasPoint(mouse.Position) ? new(-1, 0) : BodyBox.HasPoint(mouse.Position) ? new(-1, HeadRows) : Player.PlaceAt(at) != null ? at : null;
        if (e is InputEventMouseMotion)
        {
            if (Lifted != null && spot == null) { _loose = mouse.Position; QueueRedraw(); }
            if (spot is not { } to) return;
            if (Lifted != null && to.X >= 0 && Player.PlaceAt(to - _grip)?.At == Player.PlaceAt(to).At) to -= _grip;
            if (to == Cursor && _loose == null) return;
            (Cursor, _said, _loose) = (to, "", null);
            Clamp();
            QueueRedraw();
            return;
        }
        if (e is not InputEventMouseButton click) return;
        if (click is { ButtonIndex: MouseButton.Right, Pressed: true }) { if (Lifted != null) TurnOrReturn(); else Wear(); }
        if (click.ButtonIndex != MouseButton.Left) return;
        if (click.Pressed && Lifted == null && spot is { } on)
        {
            Cursor = _pressed = on;
            _grip = on.X >= 0 && Player.ItemAt(on) is { } laid ? (on - laid.At).Max(Vector2I.Zero) : Vector2I.Zero;
            Use();
        }
        else if (click.Pressed) { if (spot != null) Use(); }
        else if (Lifted != null && spot != _pressed)       // dragged there. A click only lifts, and the next one lays down
        {
            if (spot != null) Use();
            if (Lifted != null) { string why = _said; LetGo(); _said = why; }
        }
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        Color line = new(0.32f, 0.36f, 0.43f), lit = new(0.35f, 0.75f, 1f), bad = new(0.95f, 0.4f, 0.35f);
        int big = Mathf.RoundToInt(Square * 0.42f), small = Mathf.RoundToInt(Square * 0.24f);
        void Write(Vector2 at, string text, int size, Color? color = null) => DrawString(font, at, text, HorizontalAlignment.Left, -1f, size, color ?? Colors.White);

        Write(new(Stage.Position.X, Corner.Y - Square * 0.7f), "Pack", big);
        Color faint = new(0.7f, 0.74f, 0.8f);
        foreach (var place in Player.Places)
        {
            Write(Box(place.At).Position + new Vector2(0f, -Square * 0.2f), place.Name, small, faint);
            if (place.Slot)
            {
                var slot = Box(place.At).Grow(-1.5f);
                DrawRect(slot, new(0.15f, 0.13f, 0.1f));
                DrawRect(slot, new(0.6f, 0.5f, 0.3f), false, 1.5f);
                continue;
            }
            for (int y = place.At.Position.Y; y < place.At.End.Y; y++)
                for (int x = place.At.Position.X; x < place.At.End.X; x++)
                {
                    var box = Box(new(x, y, 1, 1)).Grow(-1.5f);
                    DrawRect(box, new(0.11f, 0.13f, 0.17f));
                    DrawRect(box, line, false, 1f);
                }
        }
        foreach (var laid in Player.Pack.All)
            Thing(PackKind.Named(laid.Id), Box(Player.PlaceAt(laid.At) is { Slot: true } held ? held.At : laid.Area), laid.Turned, Lifted?.Id == laid.Id ? 0.25f : 1f);

        DrawRect(Stage, line, false, 1f);

        Rect2I Spot()
        {
            if (Player.PlaceAt(Cursor) is { Slot: true } slot) return slot.At;
            return Lifted != null ? Held.Area : Player.Pack.On(Cursor)?.Area ?? new Rect2I(Cursor, Vector2I.One);
        }
        var spot = Cursor.X < 0 ? Lifted != null ? Stage : Cursor.Y < HeadRows ? HeadBox : BodyBox : Box(Spot());
        if (_loose is { } free && Lifted != null)
        {
            var size = (Vector2)Held.Covers * Square;
            Thing(Lifted, new(free - ((Vector2)_grip + Vector2.One * 0.5f) * Square, size), Turned, 0.8f, false);
        }
        else if (Lifted != null)
        {
            bool fits = Cursor.X < 0 ? Lifted.Armor != null : Player.Fits(Held);
            if (Cursor.X >= 0) { DrawRect(spot, (fits ? lit : bad) with { A = 0.25f }); Thing(Lifted, spot, Turned, 1f, false); }
            DrawRect(spot, fits ? lit : bad, false, 3f);
        }
        else DrawRect(spot, lit, false, 3f);

        var about = Lifted ?? Under;
        float below = Corner.Y + Square * (PackPlace.Board.Y + 0.7f), left = Stage.Position.X;
        if (about != null) Write(new(left, below), about.Name, big);
        string more = about == null ? "" : Player.Compared(about);
        Write(new(left, below + Square * 0.45f), _said != "" ? _said : about == null ? Player.Supplies : more == "" ? about.Note : $"{about.Note}. {more}", small, _said != "" ? lit : new(0.8f, 0.84f, 0.9f));
        bool pad = Player.UsingPad;
        string Button(string onPad, string key) => pad ? onPad : key;
        var hints = new List<string>();
        if (Lifted != null) hints.AddRange([$"{Button("A", "Enter")}  {(Cursor.X < 0 && Lifted.Armor != null ? "Put on" : "Lay down")}", $"{Button("X", "R")}  Turn", $"{Button("B", "Esc")}  Let go"]);
        else
        {
            if (about != null) hints.AddRange([$"{Button("A", "Enter")}  Lift", $"{Button("X", "R")}  Return to its rack"]);
            if (about?.Armor != null) hints.Add($"{Button("Y", "F")}  {(Worn(about) ? "Take off" : "Put on")}");
            if (about?.Tent != null) hints.Add($"{Button("Y", "F")}  Pitch");
            hints.Add($"{Button("RB", "T")}  Tidy");
            hints.Add($"{Button("B", "Esc")}  Close");
        }
        Write(new(left, below + Square * 1.05f), string.Join("        ", hints), small, new(0.7f, 0.74f, 0.8f));
    }

    private void Thing(PackKind kind, Rect2 box, bool turned, float shown, bool tile = true)
    {
        if (kind == null) return;
        if (tile) DrawRect(box.Grow(-3f), new Color(0.2f, 0.25f, 0.32f, shown));
        if (!_pictures.TryGetValue(kind.Id, out var picture)) return;
        // As large as fits, in its own shape, about the middle
        Vector2 shape = kind.Size, room = (turned ? new Vector2(box.Size.Y, box.Size.X) : box.Size) - Vector2.One * 8f;
        Vector2 size = shape * Mathf.Min(room.X / shape.X, room.Y / shape.Y);
        DrawSetTransform(box.GetCenter(), turned ? Mathf.Pi / 2f : 0f);
        DrawTextureRect(picture, new(-size * 0.5f, size), false, new(1f, 1f, 1f, shown));
        DrawSetTransform(Vector2.Zero);
    }
}
