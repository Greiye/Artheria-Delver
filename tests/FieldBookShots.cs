using System;
using System.Linq;
using System.Threading.Tasks;
using FieldBook;
using Godot;
using ParkourMovement;

// Pictures of the field-book menu in the player's hands. Run windowed: res://tests/field_book_shots.tscn -- out=/tmp/book page=options|tasks|map [dark=1]
public partial class FieldBookShots : Node
{
    private DemoPlayer _player;
    private Camera3D _camera;
    private Book _book;
    private Spread _spread;

    public override async void _Ready()
    {
        ProcessPriority = 10000;
        string Arg(string key, string none = "") => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? none;
        string page = Arg("page", "options"), dir = Arg("out", "/tmp/book");
        DirAccess.MakeDirRecursiveAbsolute(dir);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(2);
        RenderingServer.RenderLoopEnabled = false;      // nothing to see yet. Needs --fixed-fps
        if (Arg("dark") == "1")
        {
            _player.UseClass("Fighter");
            Chapter1.Open(_player, 3);
            await Frames(20);
            for (int i = 0; i < 400 && !_player.CanProcess(); i++) await Frames(1);
            await Frames(90);
        }
        _player.Camera.View = CameraView.FirstPerson;
        await Frames(60);
        foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
        string[] tabs = ["Map", "Journal", "Tasks", "Codex", "Pack", "Skills", "Options"];
        map.AddChild(_camera = new Camera3D { Fov = 48f, Near = 0.02f, Far = 400f });
        map.AddChild(_book = new Book { Tabs = tabs.Length, Open = Array.FindIndex(tabs, t => t.Equals(page, StringComparison.OrdinalIgnoreCase)) });
        var paper = new ShaderMaterial { Shader = new Shader { Code = Ink.PaperShader } };
        foreach (var (name, color) in new[] { ("paper", Ink.Paper), ("blue", Ink.Blue), ("margin", Ink.Margin) }) paper.SetShaderParameter(name, color);
        _book.Sheet.AddChild(new ColorRect { Position = new(0, Book.TabHigh), Size = new(Book.Across, Book.Down), Material = paper });
        _book.Sheet.AddChild(_spread = new Spread { Page = page, Tabs = tabs, Open = _book.Open, Player = _player, Course = map.GetNode("Course"), Size = new(Book.Across, Book.Down + Book.TabHigh) });
        await Frames(30);
        RenderingServer.RenderLoopEnabled = true;
        await Frames(6);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{dir}/{page}.png");
        _book.Sheet.GetTexture().GetImage().SavePng($"{dir}/{page}-sheet.png");
        GD.Print("shot ", page, " draws ", Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));
        GetTree().Quit();
    }

    public override void _Process(double delta)
    {
        if (_camera == null) return;
        var eye = _player.Camera.Camera.GlobalTransform.Orthonormalized();
        // Looking a little down at it
        Vector3 ahead = (-eye.Basis.Z with { Y = 0f }).Normalized(), side = ahead.Cross(Vector3.Up);
        var look = Basis.LookingAt(ahead * Mathf.Cos(0.42f) + Vector3.Down * Mathf.Sin(0.42f), Vector3.Up);
        _camera.GlobalTransform = new(look, eye.Origin);
        _camera.MakeCurrent();
        if (_book == null) return;
        // As far off as makes it 95% of the picture, the top leaning away
        float far = _book.FullHigh / 0.9f * 0.5f / Mathf.Tan(Mathf.DegToRad(_camera.Fov * 0.5f));
        float drop = (_book.FullHigh - Book.High) * 0.5f;
        var lean = look * new Basis(Vector3.Right, Mathf.DegToRad(-4f));
        _book.GlobalTransform = new(lean, eye.Origin - look.Z * far - look.Y * (drop - 0.004f));
        var ik = _player.Weapons.Ik;
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 wrist = _book.GlobalTransform * new Vector3(s * (Book.Wide * 0.5f + 0.03f), -Book.High * 0.5f + 0.03f, -0.085f);
            var hand = new HandIK.Hand { Target = wrist, Weight = 1f, Reach = 0.3f, Joint = Vector3.Down + side * s * 0.5f, Aim = (lean.Y * 0.8f - lean.X * s * 0.5f - lean.Z * 0.35f).Normalized(), Up = (lean.X * s + lean.Z * 0.7f).Normalized(), AimWeight = 1f };
            if (s < 0) ik.Left = hand; else ik.Right = hand;
        }
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    // What is on the sheet
    private partial class Spread : Control
    {
        public string Page; public string[] Tabs; public int Open; public DemoPlayer Player; public Node Course;
        private const float Top = Book.TabHigh, Left = 140f, Right = 1140f, RowHigh = 56f;

        private void Text(FontFile font, float x, float y, string text, int size, Color color, float wide = -1f, HorizontalAlignment how = HorizontalAlignment.Left) => DrawString(font, new(x, Top + y), text, how, wide, size, color);
        private void Wash(float x, float y, float wide)      // a stroke of lamp amber behind the chosen row
        {
            DrawColoredPolygon([new(x - 20f, Top + y - 40f), new(x + wide * 0.5f, Top + y - 44f), new(x + wide + 8f, Top + y - 38f), new(x + wide, Top + y + 13f), new(x + wide * 0.4f, Top + y + 16f), new(x - 14f, Top + y + 12f)], Ink.Amber with { A = 0.5f });
        }
        private void Tally(float right, float y, int count, Color color)
        {
            int gates = count / 5, rest = count % 5;
            float x = right - gates * 48f - (rest > 0 ? rest * 9f : 0f);
            for (int g = 0; g < gates; g++, x += 48f)
            {
                for (int i = 0; i < 4; i++) DrawLine(new(x + i * 9f, Top + y - 25f + i % 2 * 2f), new(x + i * 9f - 2f, Top + y + 2f), color, 3.2f, true);
                DrawLine(new(x - 7f, Top + y - 4f), new(x + 33f, Top + y - 20f), color, 3.2f, true);
            }
            for (int i = 0; i < rest; i++) DrawLine(new(x + i * 9f, Top + y - 25f + i % 2 * 2f), new(x + i * 9f - 2f, Top + y + 2f), color, 3.2f, true);
        }
        private void Rows(float y, string[] rows, int chosen)
        {
            for (int i = 0; i < rows.Length; i++)
            {
                if (i == chosen) Wash(Left, y + i * RowHigh, 780f);
                Text(Ink.Plain, Left, y + i * RowHigh, rows[i], 40, Ink.Dark);
            }
        }
        private void Keys(params string[] keys)
        {
            float x = Left;
            foreach (string key in keys)
            {
                string[] two = key.Split('|');
                float wide = Ink.Plain.GetStringSize(two[0], fontSize: 30).X;
                DrawStyleBox(new StyleBoxFlat { BgColor = Ink.Dark, CornerRadiusTopLeft = 15, CornerRadiusTopRight = 15, CornerRadiusBottomLeft = 15, CornerRadiusBottomRight = 15 }, new(x, Top + 1030f, wide + 26f, 38f));
                Text(Ink.Plain, x + 13f, 1059f, two[0], 30, Ink.Paper);
                Text(Ink.Plain, x + wide + 38f, 1059f, two[1], 32, Ink.Faded);
                x += wide + 38f + Ink.Plain.GetStringSize(two[1], fontSize: 32).X + 40f;
            }
        }

        public override void _Draw()
        {
            float each = Book.Across * 0.94f / Tabs.Length;
            for (int i = 0; i < Tabs.Length; i++)
            {
                float x = Book.Across * 0.03f + each * i;
                DrawRect(new(x, 0f, each, Top), i == Open ? new Color("dcb566") : new Color("8a6d3a"));
                DrawString(Ink.Title, new(x, 66f), Tabs[i], HorizontalAlignment.Center, each, 54, i == Open ? Ink.Dark : new Color("2b1f0e"));
            }
            if (Page == "options") Options(); else if (Page == "tasks") Tasks(); else Map();
        }

        private void Options()
        {
            Text(Ink.Title, Left, 92f, "Options", 76, Ink.Dark);
            Rows(188f, ["Moves and buttons", "Movement", "Combat", "Classes", "World", "Practice", "Graphics", "Camera and screen", "Sound", "Developer"], 6);
            Rows(188f + 11 * RowHigh, ["Start over", "Main menu", "Quit"], -1);
            Keys("A|Change", "LB RB|Tabs", "Y|Undo changes", "B|Close");
            Text(Ink.Title, Right, 92f, "Graphics", 76, Ink.Dark);
            (string, string, int)[] rows = [("Preset", "High", 0), ("Render resolution", "100%", 0), ("Sun shadows", "High", 10), ("Lamp and torch shadows", "On", 8), ("Ambient shading", "On", 9), ("Reflections", "On", 20), ("Fog beams", "On", 15), ("Glow", "On", 6), ("View distance", "Far", 9), ("Smoothing", "Off", 0), ("Frame limit", "Off", 0)];
            for (int i = 0; i < rows.Length; i++)
            {
                float y = 188f + i * RowHigh;
                var (name, value, cost) = rows[i];
                if (i == 2) Wash(Right, y, 830f);
                Text(Ink.Plain, Right, y, name, 40, Ink.Dark);
                Text(Ink.Plain, Right + 440f, y, value, 40, Ink.Dark);
                Tally(Right + 820f, y, cost, cost >= 15 ? Ink.Rust : Ink.Dark);
            }
            DrawLine(new(Right, Top + 820f), new(Right + 820f, Top + 818f), Ink.Dark, 2.5f, true);
            Text(Ink.Plain, Right, 862f, "Cost of these choices", 40, Ink.Dark);
            Text(Ink.Plain, Right, 862f, "77 of 100", 40, Ink.Dark, 820f, HorizontalAlignment.Right);
            Text(Ink.Note, Right, 938f, "Off, nothing is drawn a second time for the sun,", 40, Ink.Faded);
            Text(Ink.Note, Right, 986f, "which also saves the most draw calls.", 40, Ink.Faded);
        }

        private void Tasks()
        {
            Text(Ink.Title, Left, 92f, "Tasks", 76, Ink.Dark);
            Text(Ink.Note, Left, 188f, "Project Delve", 46, Ink.Faded);
            Rows(188f + RowHigh, ["Find the Dealmaker", "Climb to the temple door", "Take the core from Floor 3"], 0);
            Text(Ink.Note, Left, 188f + 5 * RowHigh, "On the side", 46, Ink.Faded);
            Rows(188f + 6 * RowHigh, ["A weapon from the red awning", "Learn a word of Elven", "Coins on the high ledges"], -1);
            Text(Ink.Note, Left, 188f + 10 * RowHigh, "Done", 46, Ink.Faded);
            Text(Ink.Plain, Left, 188f + 11 * RowHigh, "Walk up the market", 40, Ink.Faded);
            DrawLine(new(Left - 6f, Top + 176f + 11 * RowHigh), new(Left + 318f, Top + 172f + 11 * RowHigh), Ink.Faded, 3f, true);
            Keys("A|Follow", "LB RB|Tabs", "X|Show on map", "B|Close");
            Text(Ink.Title, Right, 92f, "Find the Dealmaker", 76, Ink.Dark);
            string[] story = ["He lends to anyone who will go down below.", "They say he drinks at The Last Coin, at the end", "of the street. Nobody there says his name twice."];
            for (int i = 0; i < story.Length; i++) Text(Ink.Note, Right, 628f + i * 50f, story[i], 42, Ink.Dark);
            (string, bool)[] steps = [("Buy a weapon at the red awning", true), ("Ask at the bar of The Last Coin", false), ("Agree what he lends you", false)];
            for (int i = 0; i < steps.Length; i++)
            {
                float y = 812f + i * RowHigh;
                DrawPolyline([new(Right, Top + y - 26f), new(Right + 27f, Top + y - 28f), new(Right + 28f, Top + y), new(Right + 1f, Top + y + 1f), new(Right, Top + y - 28f)], Ink.Dark, 3f, true);
                if (steps[i].Item2) DrawPolyline([new(Right + 5f, Top + y - 15f), new(Right + 13f, Top + y - 4f), new(Right + 36f, Top + y - 38f)], Ink.Rust, 4.5f, true);
                Text(Ink.Plain, Right + 52f, y, steps[i].Item1, 40, steps[i].Item2 ? Ink.Faded : Ink.Dark);
            }
        }

        private void Map()
        {
            Text(Ink.Title, Left, 92f, "Training grounds", 76, Ink.Dark);
            var all = TestStations.All.Where(s => Mathf.Abs(s.Position.X) < 42f && Mathf.Abs(s.Position.Z) < 42f).ToArray();
            string[] names = ["Mantle", "Vault", "Run up a wall", "Wall kicks", "Wall-run and leap", "Slide", "Precision jumps", "Ledges", "Pole"];
            var picks = names.Select(n => all.First(s => s.Title == n)).ToArray();
            Rows(188f, names, 2);
            DrawMultilineString(Ink.Note, new(Left, Top + 188f + 10 * RowHigh), picks[2].Hint, HorizontalAlignment.Left, 780f, 42, -1, Ink.Faded);
            Keys("A|Go there", "LB RB|Tabs", "Y|Draw on it", "B|Close");
            Vector2 Flat(Vector3 v) => new(v.X, v.Z);
            Rect2 ground = new(Flat(all[0].Position), Vector2.One);
            foreach (var s in all) ground = ground.Expand(Flat(s.Position));
            ground = ground.Grow(5f);
            Rect2 on = new(Right - 10f, Top + 70f, 850f, 960f);
            float zoom = Mathf.Min(on.Size.X / ground.Size.X, on.Size.Y / ground.Size.Y);
            Vector2 from = on.GetCenter() - ground.Size * zoom * 0.5f;
            Vector2 At(Vector2 w) => from + (w - ground.Position) * zoom;
            var random = new Random(3);
            float Shake() => random.NextSingle() * 2.4f - 1.2f;
            void Box(Rect2 r, float width, bool hatch)
            {
                Vector2 a = At(r.Position), b = At(r.End);
                Vector2[] c = [a, new(b.X, a.Y), b, new(a.X, b.Y)];
                if (hatch) for (float d = 7f; d < b.X - a.X + b.Y - a.Y; d += 7f)
                {
                    float h = b.Y - a.Y, w = b.X - a.X;
                    DrawLine(new(a.X + Mathf.Min(d, w), a.Y + Mathf.Max(0f, d - w)), new(a.X + Mathf.Max(0f, d - h), a.Y + Mathf.Min(d, h)), Ink.Dark with { A = 0.5f }, 1.5f, true);
                }
                for (int i = 0; i < 4; i++) DrawLine(c[i] + new Vector2(Shake(), Shake()), c[(i + 1) % 4] + new Vector2(Shake(), Shake()), Ink.Dark, width, true);
            }
            foreach (var n in Course.GetChildren().OfType<Node3D>())
            {
                var box = n.Transform * RandomCourse.Bounds(n);
                Rect2 r = new(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z);
                if (r.Size.X < 60f && r.Size.Y < 60f && ground.Encloses(r) && r.Size.X > 0.2f && r.Size.Y > 0.2f) Box(r, 2.4f, box.Size.Y > 1f);
            }
            for (int i = 0; i < picks.Length; i++)
            {
                Vector2 p = At(Flat(picks[i].Position));
                if (i == 2) DrawCircle(p, 30f, Ink.Amber with { A = 0.55f });
                DrawLine(p - new Vector2(9f, 9f), p + new Vector2(9f, 9f), Ink.Rust, 5f, true);
                DrawLine(p - new Vector2(9f, -9f), p + new Vector2(9f, -9f), Ink.Rust, 5f, true);
                float wide = Ink.Note.GetStringSize(names[i], fontSize: 36).X;
                DrawString(Ink.Note, new(Mathf.Min(p.X + 16f, on.End.X - wide), p.Y - 12f), names[i], fontSize: 36, modulate: Ink.Dark);
            }
            Vector2 me = At(Flat(Player.GlobalPosition));
            DrawArc(me, 13f, 0f, Mathf.Tau, 24, Ink.Rust, 4f, true);
            DrawCircle(me, 4f, Ink.Rust);
            DrawString(Ink.Note, me + new Vector2(20f, 34f), "I am here", fontSize: 36, modulate: Ink.Rust);
        }

        public override void _Ready()
        {
            if (Page != "tasks") return;
            var ink = new ShaderMaterial { Shader = new Shader { Code = Ink.SketchShader } };
            ink.SetShaderParameter("ink", Ink.Dark);
            AddChild(new TextureRect { Texture = GD.Load<Texture2D>("res://demo/menu/campaign.jpg"), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Position = new(Right - 10f, Top + 120f), Size = new(830f, 450f), StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Material = ink });
        }
    }
}
