using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Seeing to wounds by hand, with the game paused. The body stands on the left as an X-ray, bones and all, with what is wrong lit on
// it; a part is chosen with the stick and what ails it is written on the right. Treating it is winding the bandage round the limb
// yourself: the stick, or the mouse with its button held, goes round and each steady turn lays a layer. Every bandage or wrap started
// takes one from the kits carried. WoundCare and Winding have the rules; this is only the screen.
// Opened from the pause menu, or by whoever calls Open.
public partial class WoundCareScreen : CanvasLayer
{
    public DemoPlayer Player { get; set; }
    public Combatant Self => Player.Classes.Self;
    public BodyZone Chosen { get; private set; } = BodyZone.Torso;
    public Winding Winding { get; private set; }        // null while choosing
    public string Note { get; private set; } = "";
    public int Kits => Player.Kits.Infinite ? 99 : Player.Kits.Count;

    private bool _wasPaused, _leaving;
    private Input.MouseModeEnum _mouse;
    private Sheet _sheet;

    public static WoundCareScreen Open(DemoPlayer player)
    {
        var root = player.GetTree().Root;
        if (root.GetNodeOrNull<WoundCareScreen>("WoundCareScreen") is { } on) return on;
        var screen = new WoundCareScreen { Name = "WoundCareScreen", Player = player, Layer = 60, ProcessMode = ProcessModeEnum.Always };
        root.AddChild(screen);
        return screen;
    }

    public override void _Ready()
    {
        PauseMenu.UsePad();
        (_wasPaused, _mouse) = (GetTree().Paused, Input.MouseMode);
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        AddChild(_sheet = new Sheet { Name = "Sheet", Screen = this, MouseFilter = Control.MouseFilterEnum.Ignore });
        _sheet.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        // The worst of it first
        foreach (var zone in Wounds.All) if (Self.Wounds.Bleed(zone) > Self.Wounds.Bleed(Chosen) || (Self.Wounds.Bleed(zone) == Self.Wounds.Bleed(Chosen) && Self.Wounds.Health(zone) < Self.Wounds.Health(Chosen))) Chosen = zone;
    }

    public override void _ExitTree() => (GetTree().Paused, Input.MouseMode) = (_wasPaused, _mouse);

    // Which part is next to which on the page: left, right, up, down. Their left arm is on the page's left
    private static readonly Dictionary<BodyZone, BodyZone[]> Beside = new()
    {
        [BodyZone.Head] = [BodyZone.LeftArm, BodyZone.RightArm, BodyZone.Head, BodyZone.Torso],
        [BodyZone.Torso] = [BodyZone.LeftArm, BodyZone.RightArm, BodyZone.Head, BodyZone.LeftLeg],
        [BodyZone.LeftArm] = [BodyZone.LeftArm, BodyZone.Torso, BodyZone.Head, BodyZone.LeftLeg],
        [BodyZone.RightArm] = [BodyZone.Torso, BodyZone.RightArm, BodyZone.Head, BodyZone.RightLeg],
        [BodyZone.LeftLeg] = [BodyZone.LeftArm, BodyZone.RightLeg, BodyZone.Torso, BodyZone.LeftLeg],
        [BodyZone.RightLeg] = [BodyZone.LeftLeg, BodyZone.RightArm, BodyZone.Torso, BodyZone.RightLeg],
    };

    public override void _Input(InputEvent e)
    {
        if (_leaving) return;
        if (e.IsActionPressed("ui_cancel") || e.IsActionPressed("pause")) { if (Winding != null) Finish(); else _leaving = true; }
        else if (Winding != null) return;
        else if (e.IsActionPressed("ui_accept")) Treat();
        else if (e.IsActionPressed("ui_left")) Chosen = Beside[Chosen][0];
        else if (e.IsActionPressed("ui_right")) Chosen = Beside[Chosen][1];
        else if (e.IsActionPressed("ui_up")) Chosen = Beside[Chosen][2];
        else if (e.IsActionPressed("ui_down")) Chosen = Beside[Chosen][3];
        else return;
        GetViewport().SetInputAsHandled();
    }

    public void Choose(BodyZone zone) { if (Winding == null) Chosen = zone; }

    // Takes a kit and starts the winding, if this part wants anything and there is a kit to take
    public bool Treat()
    {
        if (Winding != null) return false;
        var care = WoundCare.Wants(Self.Wounds, Chosen);
        if (care == Care.None) { Note = "Nothing to see to there"; return false; }
        if (Kits <= 0) { Note = "No bandages left"; return false; }
        if (!Player.Kits.Infinite) Player.Kits.Count--;
        Winding = new Winding(WoundCare.Turns(Self.Wounds, Chosen));
        Doing = care;
        Note = "";
        return true;
    }

    public Care Doing { get; private set; }

    // The hand, from the middle of the limb: the stick as it is held, or the mouse while its button is down
    public void Wind(Vector2? hand, float dt)
    {
        if (Winding == null) return;
        Winding.Feed(hand, dt);
        if (Winding.Done) Finish();
    }

    // Tied off, with however much was wound
    public void Finish()
    {
        if (Winding == null) return;
        float quality = Winding.Quality;
        bool any = WoundCare.Apply(Self, Chosen, Winding);
        Note = !any ? "Unwound again. The bandage is spent" : Doing == Care.Bandage
            ? (Self.Wounds.Bleed(Chosen) > 0 ? "Too little: it still bleeds" : quality > 0.85f ? "Bandaged, and neatly" : "Bandaged")
            : quality > 0.85f ? "Wrapped firm" : quality > 0.5f ? "Wrapped" : "Wrapped loosely";
        Winding = null;
    }

    public override void _Process(double delta)
    {
        if (_leaving) { if (!Input.IsActionPressed("ui_cancel") && !Input.IsActionPressed("ui_accept") && !Input.IsActionPressed("pause")) QueueFree(); return; }
        if (Winding != null)
        {
            Vector2 stick = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
            Vector2? hand = stick.Length() > 0.5f ? stick : Input.IsMouseButtonPressed(MouseButton.Left) ? (_sheet.GetLocalMousePosition() - _sheet.Ring) / _sheet.RingSize : null;
            Hand = hand;
            Wind(hand, (float)delta);
        }
        _sheet.QueueRedraw();
    }

    public Vector2? Hand { get; private set; }

    // ---------- the page ----------
    private partial class Sheet : Control
    {
        public WoundCareScreen Screen;
        public Vector2 Ring { get; private set; }
        public float RingSize { get; private set; } = 100f;

        private static readonly Color Back = new(0.035f, 0.05f, 0.045f, 0.97f), Line = new(0.56f, 0.66f, 0.58f), Dim = new(0.3f, 0.38f, 0.33f), Flesh = new(0.2f, 0.42f, 0.4f, 0.42f), Lit = new(0.45f, 0.8f, 0.75f, 0.55f),
            Bone = new(0.86f, 0.93f, 0.9f), Blood = new(0.9f, 0.2f, 0.16f), Cloth = new(0.93f, 0.9f, 0.8f), Gold = new(0.95f, 0.8f, 0.3f), Ink = new(0.05f, 0.07f, 0.06f);
        private static readonly Dictionary<string, Texture2D> Arts = new();
        private static readonly (BodyZone Zone, string[] Paths)[] Parts =
        [
            (BodyZone.Torso, [BodyArt.Torso]), (BodyZone.Head, [BodyArt.Head]), (BodyZone.LeftArm, [BodyArt.LeftArm, BodyArt.LeftHand]), (BodyZone.RightArm, [BodyArt.RightArm, BodyArt.RightHand]),
            (BodyZone.LeftLeg, [BodyArt.LeftLeg, BodyArt.LeftFoot]), (BodyZone.RightLeg, [BodyArt.RightLeg, BodyArt.RightFoot]),
        ];
        // The middle of each part, in metres on a 1.8 m body, x to the page's right
        private static readonly Vector2[] Middles = [new(0f, 1.66f), new(0f, 1.22f), new(-0.26f, 1.22f), new(0.26f, 1.22f), new(-0.11f, 0.5f), new(0.11f, 0.5f)];
        // The bones of each, as lines from point to point
        private static readonly (BodyZone Zone, Vector2[] Line, float Thick)[] Bones = MakeBones();

        private Font _font;
        private Vector2 _feet;
        private float _metre;

        public override void _Ready() => _font = ThemeDB.FallbackFont;

        private static Texture2D Art(string path)
        {
            if (Arts.TryGetValue(path, out var made)) return made;
            using var image = new Image();
            var error = image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {BodyArt.Wide} {BodyArt.High}' width='{BodyArt.Wide}' height='{BodyArt.High}'><path fill='#fff' d='{path}'/></svg>", 0.75f);
            return Arts[path] = error == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
        }

        private static (BodyZone, Vector2[], float)[] MakeBones()
        {
            var all = new List<(BodyZone, Vector2[], float)>();
            void Add(BodyZone zone, float thick, params float[] xy)
            {
                var line = new Vector2[xy.Length / 2];
                for (int i = 0; i < line.Length; i++) line[i] = new(xy[i * 2], xy[i * 2 + 1]);
                all.Add((zone, line, thick));
            }
            // Skull and jaw
            var skull = new float[26];
            for (int i = 0; i < 13; i++) (skull[i * 2], skull[i * 2 + 1]) = (Mathf.Cos(i / 12f * Mathf.Tau) * 0.085f, 1.69f + Mathf.Sin(i / 12f * Mathf.Tau) * 0.1f);
            Add(BodyZone.Head, 3f, skull);
            Add(BodyZone.Head, 3f, -0.06f, 1.62f, -0.045f, 1.565f, 0.045f, 1.565f, 0.06f, 1.62f);
            Add(BodyZone.Head, 2f, -0.045f, 1.7f, -0.02f, 1.7f); Add(BodyZone.Head, 2f, 0.02f, 1.7f, 0.045f, 1.7f);
            // Spine, a bone at a time, collar bones, ribs and hips
            for (float y = 1.52f; y > 1.0f; y -= 0.045f) Add(BodyZone.Torso, 5f, 0f, y, 0f, y - 0.028f);
            Add(BodyZone.Torso, 4f, -0.02f, 1.47f, -0.17f, 1.45f); Add(BodyZone.Torso, 4f, 0.02f, 1.47f, 0.17f, 1.45f);
            for (int i = 0; i < 6; i++)
            {
                float y = 1.41f - i * 0.045f, wide = 0.125f + i * 0.008f;
                foreach (float side in new[] { -1f, 1f }) Add(BodyZone.Torso, 2.5f, side * 0.015f, y, side * wide * 0.6f, y + 0.012f, side * wide, y - 0.02f, side * wide * 0.85f, y - 0.05f);
            }
            foreach (float side in new[] { -1f, 1f }) Add(BodyZone.Torso, 4f, side * 0.02f, 1.0f, side * 0.13f, 1.04f, side * 0.15f, 0.98f, side * 0.09f, 0.92f, side * 0.02f, 0.94f);
            foreach (var (arm, leg, side) in new[] { (BodyZone.LeftArm, BodyZone.LeftLeg, -1f), (BodyZone.RightArm, BodyZone.RightLeg, 1f) })
            {
                Add(arm, 5f, side * 0.19f, 1.44f, side * 0.295f, 1.14f);
                Add(arm, 3f, side * 0.295f, 1.12f, side * 0.375f, 0.87f); Add(arm, 3f, side * 0.315f, 1.12f, side * 0.395f, 0.88f);
                for (int f = 0; f < 4; f++) Add(arm, 2f, side * 0.385f, 0.85f, side * (0.38f + f * 0.014f), 0.76f);
                Add(leg, 6f, side * 0.1f, 0.95f, side * 0.105f, 0.54f);
                Add(leg, 4.5f, side * 0.105f, 0.5f, side * 0.105f, 0.09f); Add(leg, 2.5f, side * 0.135f, 0.5f, side * 0.13f, 0.1f);
                Add(leg, 3f, side * 0.105f, 0.07f, side * 0.13f, 0.0f, side * 0.15f, -0.04f);
            }
            return [.. all];
        }

        private Vector2 P(Vector2 metres) => _feet + new Vector2(metres.X, -metres.Y) * _metre;
        private void Write(Vector2 at, string text, int size, Color color, float wide = -1f, HorizontalAlignment align = HorizontalAlignment.Left) => DrawString(_font, at, text, align, wide, size, color);

        public override void _Draw()
        {
            Vector2 all = Size;
            var wounds = Screen.Self.Wounds;
            float beat = Mathf.Sin(Time.GetTicksMsec() * 0.008f) * 0.5f + 0.5f, u = all.Y / 720f;
            int S(float size) => Mathf.RoundToInt(size * u);
            DrawRect(new Rect2(Vector2.Zero, all), Back);
            // Top and bottom bars
            DrawRect(new Rect2(0f, 28f * u, all.X, 34f * u), new Color(Line, 0.16f));
            Write(new(40f * u, 53f * u), "CURE", S(22), Line);
            Write(new(150f * u, 53f * u), $"BANDAGES  x{Screen.Kits}", S(20), Screen.Kits > 0 ? Line : Blood);
            DrawRect(new Rect2(0f, all.Y - 58f * u, all.X, 34f * u), new Color(Line, 0.16f));
            Write(new(40f * u, all.Y - 34f * u), Screen.Winding == null ? "Stick: choose a part      A / Enter: treat it      B / Esc: back" : "Round the limb with the stick, or the mouse held down. Steady turns lie flat      B / Esc: tie it off", S(16), Line);

            // The body, seen through
            (_metre, _feet) = (all.Y * 0.4f, new Vector2(all.X * 0.29f, all.Y * 0.87f));
            var page = new Rect2(P(new(-362f / 640f, 1285f / 667f)), new Vector2(BodyArt.Wide / 640f, BodyArt.High / 667f) * _metre);
            foreach (var (zone, paths) in Parts)
            {
                bool chosen = zone == Screen.Chosen;
                foreach (string path in paths) if (Art(path) is { } art) DrawTextureRect(art, page, false, chosen ? Lit : Flesh);
            }
            foreach (var (zone, line, thick) in Bones)
            {
                bool broken = wounds.Broken(zone) && thick >= 4.5f && WoundsLimb(zone);
                var ink = broken ? Blood.Lerp(Bone, beat * 0.4f) : new Color(Bone, zone == Screen.Chosen ? 1f : 0.72f);
                var points = new Vector2[line.Length];
                for (int i = 0; i < line.Length; i++) points[i] = P(line[i]);
                if (broken && points.Length == 2)
                {
                    // Snapped in the middle, the ends apart
                    Vector2 mid = (points[0] + points[1]) * 0.5f, along = (points[1] - points[0]).Normalized(), across = new Vector2(-along.Y, along.X) * 4f * u;
                    DrawLine(points[0], mid - along * 3f * u + across, ink, thick * u, true);
                    DrawLine(mid + along * 3f * u - across, points[1], ink, thick * u, true);
                }
                else DrawPolyline(points, ink, thick * u, true);
            }
            foreach (var zone in Wounds.All)
            {
                Vector2 at = P(Middles[(int)zone]);
                if (wounds.Bleed(zone) > 0)
                {
                    float big = (wounds.Bleed(zone) == 2 ? 15f : 10f) * u;
                    DrawCircle(at, big * (0.8f + beat * 0.35f), new Color(Blood, 0.85f));
                    DrawArc(at, big * 1.5f, 0f, Mathf.Tau, 24, new Color(Blood, 0.5f * beat), 2f * u, true);
                }
                else if (wounds.Dressed(zone) > 0f || wounds.Wrapped(zone) > 0f)
                {
                    // A strip across it, three for a wrap
                    int strips = wounds.Wrapped(zone) > 0f ? 3 : 1;
                    float half = (zone == BodyZone.Torso ? 0.16f : zone == BodyZone.Head ? 0.09f : 0.065f) * _metre;
                    for (int i = 0; i < strips; i++) DrawLine(at + new Vector2(-half, (i - (strips - 1) * 0.5f) * 9f * u + 3f * u), at + new Vector2(half, (i - (strips - 1) * 0.5f) * 9f * u - 3f * u), Cloth, 6f * u, true);
                }
                else if (wounds.Health(zone) < 0.995f) DrawArc(at, 9f * u, 0f, Mathf.Tau, 20, new Color(Gold, 0.5f + 0.4f * (1f - wounds.Health(zone))), 2.5f * u, true);
            }
            // Rings on the chosen part
            Vector2 aim = P(Middles[(int)Screen.Chosen]);
            for (int i = 1; i <= 3; i++) DrawArc(aim, (14f + i * 13f) * u, 0f, Mathf.Tau, 40, new Color(1f, 1f, 1f, 0.55f - i * 0.13f), 1.5f * u, true);

            // What ails it
            float left = all.X * 0.56f, wide = all.X * 0.38f, top = 110f * u;
            DrawRect(new Rect2(left, top, wide, 34f * u), Line);
            Write(new(left + 12f * u, top + 25f * u), Wounds.Name(Screen.Chosen).ToUpper(), S(20), Ink);
            if (Screen.Winding is { } winding) DrawWinding(winding, new Rect2(left, top + 46f * u, wide, all.Y - top - 130f * u), u, wounds);
            else
            {
                Write(new(left + 12f * u, top + 70f * u), "CONDITION:", S(18), Line);
                DrawMultilineString(_font, new(left + 12f * u, top + 100f * u), WoundCare.Condition(wounds, Screen.Chosen), HorizontalAlignment.Left, wide - 24f * u, S(18), -1, Colors.White);
                var care = WoundCare.Wants(wounds, Screen.Chosen);
                if (care != Care.None)
                {
                    DrawRect(new Rect2(left, top + 190f * u, wide, 30f * u), new Color(Line, 0.16f));
                    Write(new(left + 12f * u, top + 212f * u), $"{(care == Care.Bandage ? "BANDAGE" : "WRAP")}     {WoundCare.Turns(wounds, Screen.Chosen)} turns round", S(17), Screen.Kits > 0 ? Gold : Dim);
                }
                if (Screen.Note != "") Write(new(left + 12f * u, top + 262f * u), Screen.Note, S(18), Cloth);
                // The rest of them, one line each
                float row = top + 310f * u;
                foreach (var zone in Wounds.All)
                {
                    bool bad = wounds.Bleed(zone) > 0;
                    Write(new(left + 12f * u, row), Wounds.Name(zone), S(15), zone == Screen.Chosen ? Colors.White : Line);
                    DrawRect(new Rect2(left + 150f * u, row - 11f * u, 180f * u, 10f * u), new Color(Line, 0.2f));
                    DrawRect(new Rect2(left + 150f * u, row - 11f * u, 180f * u * wounds.Health(zone), 10f * u), bad ? Blood : wounds.Health(zone) < 0.5f ? Gold : Line);
                    Write(new(left + 342f * u, row), bad ? (wounds.Bleed(zone) == 2 ? "bleeding heavily" : "bleeding") : wounds.Broken(zone) ? "broken" : wounds.Wrapped(zone) > 0f ? "wrapped" : wounds.Dressed(zone) > 0f ? "bandaged" : "", S(14), bad ? Blood : Dim);
                    row += 24f * u;
                }
            }
            Write(new(left, all.Y - 84f * u), "CURE", S(18), Line);
            Write(new(left, all.Y - 84f * u), $"{WoundCare.Cure(wounds)}%", S(22), Colors.White, wide, HorizontalAlignment.Right);
        }

        private static bool WoundsLimb(BodyZone zone) => Wounds.IsLimb(zone);

        // The limb lying across, the bandage on it so far, and the ring the hand goes round
        private void DrawWinding(Winding winding, Rect2 room, float u, Wounds wounds)
        {
            Ring = room.Position + new Vector2(room.Size.X * 0.5f, room.Size.Y * 0.47f);
            RingSize = Mathf.Min(room.Size.X, room.Size.Y) * 0.36f;
            float thick = RingSize * 0.62f, length = room.Size.X * 0.92f;
            // The limb, and the wound on it
            var limb = new Rect2(Ring - new Vector2(length, thick) * 0.5f, new Vector2(length, thick));
            DrawRect(limb, new Color(0.2f, 0.42f, 0.4f, 0.55f));
            DrawRect(limb, new Color(Line, 0.8f), false, 2f * u);
            DrawLine(new(limb.Position.X + 8f * u, Ring.Y), new(limb.End.X - 8f * u, Ring.Y), new Color(Bone, 0.5f), thick * 0.22f);
            if (Screen.Doing == Care.Bandage) DrawCircle(Ring, thick * 0.2f, new Color(Blood, 0.9f));
            // One slanted strip a layer, side by side and then over each other; a loose one is greyer and sits crooked
            float strip = thick * 0.42f;
            float turns = winding.Turns;
            for (int i = 0; i <= winding.Layers && i < winding.Needed; i++)
            {
                float done = i < winding.Layers ? 1f : turns - winding.Layers;
                if (done <= 0.02f) continue;
                float neat = i < winding.Layers ? winding.Neatness[i] : 1f;
                float x = Ring.X + (i - (winding.Needed - 1) * 0.5f) * strip * 0.8f, lean = strip * (0.35f + (1f - neat) * 0.5f);
                Vector2 from = new(x - lean, limb.Position.Y - 3f * u), to = new(x + lean, limb.End.Y + 3f * u);
                DrawLine(from, from.Lerp(to, done), Cloth.Darkened((1f - neat) * 0.35f), strip, true);
            }
            // The ring, how far round, and the hand on it
            DrawArc(Ring, RingSize, 0f, Mathf.Tau, 64, new Color(1f, 1f, 1f, 0.3f), 2f * u, true);
            float part = turns - Mathf.Floor(turns), way = winding.Angle < 0f ? -1f : 1f;
            if (part > 0.01f) DrawArc(Ring, RingSize, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + way * part * Mathf.Tau, 64, Gold, 5f * u, true);
            if (Screen.Hand is { } hand && hand.Length() > 0.5f) DrawCircle(Ring + hand.Normalized() * RingSize, 11f * u, Colors.White);
            else Write(new(room.Position.X, Ring.Y + RingSize + 30f * u), "Hold the stick out and lead it round", Mathf.RoundToInt(15f * u), Line, room.Size.X, HorizontalAlignment.Center);
            bool fast = winding.Pace > 0f && winding.Pace < Winding.SteadyTurn;
            Write(new(room.Position.X + 12f * u, room.Position.Y + 24f * u), $"{(Screen.Doing == Care.Bandage ? "BANDAGE" : "WRAP")}   layer {Mathf.Min(winding.Layers + 1, winding.Needed)} of {winding.Needed}", Mathf.RoundToInt(18f * u), Gold);
            Write(new(room.Position.X, room.Position.Y + 24f * u), fast ? "too fast: it lies loose" : winding.Pace > 0f ? "steady" : "", Mathf.RoundToInt(16f * u), fast ? Blood : Line, room.Size.X - 12f * u, HorizontalAlignment.Right);
        }
    }
}
