using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Stills of the open-world area, and with --write-movie a clip of it. Needs a window (xvfb-run and Vulkan).
//   godot --path . res://tests/open_world_shots.tscn -- out=/tmp/world [only=market,ferry] [film=1]
public partial class OpenWorldShots : OpenWorldProbe
{
    private string _dir, _only;

    private static string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];

    protected override async Task Run()
    {
        (_dir, _only) = (Arg("out") ?? "/tmp/world", Arg("only"));
        string film = Arg("film");
        DirAccess.MakeDirRecursiveAbsolute(_dir);
        GetViewport().Disable3D = film == null;
        if (film != null) GetViewport().Scaling3DScale = 0.5f;
        foreach (var layer in Map.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>()) if (film == null || layer.Name != "Journal") layer.Visible = false;
        World.Journal.Folder = "user://journal_shots";
        if (film != null) await Film(film); else await Stills();
    }

    private bool Wants(string name) => _only == null || _only.Split(',').Any(name.Contains);

    private async Task Shot(string name, Vector3? from = null, Vector3? to = null)
    {
        if (!Wants(name)) return;
        Camera3D camera = null, was = GetViewport().GetCamera3D();
        if (from is { } eye)
        {
            AddChild(camera = new Camera3D { Far = 160f, Fov = 65f });
            camera.LookAtFromPosition(World.GlobalPosition + eye, World.GlobalPosition + to.Value);
            camera.MakeCurrent();
        }
        GetViewport().Disable3D = false;
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
        GetViewport().Disable3D = true;
        if (camera != null) { was.MakeCurrent(); camera.QueueFree(); }
    }

    private async Task Put(float x, float z, float yaw, float y = 0.1f, int frames = 90)
    {
        Player.GoTo(World.At(x, y, z), yaw, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(frames);
    }

    private async Task Stills()
    {
        if (Wants("map")) { await Put(96f, 122f, 0f); foreach (var c in World.Cells.Cells) World.Cells.Settle(World.At(c.X * 64 + 32, 0, c.Y * 64 + 32)); await Shot("map", new(128f, 135f, 215f), new(128f, 0f, 110f)); }
        if (Wants("1_start")) { await Put(96f, 122f, 0f); await Shot("1_start"); }
        if (Wants("2_market")) { await Put(96f, 101f, 0.3f); await Shot("2_market", new(99.5f, 2.6f, 101f), new(88f, 1f, 84f)); }
        if (Wants("2_stalls")) { await Put(96f, 101f, 0.3f); await Shot("2_stalls", new(86.5f, 1.8f, 89f), new(83f, 1.1f, 82f)); }
        if (Wants("2_sit")) { await Put(96f, 101f, 0.3f); await Shot("2_sit", new(87f, 1.6f, 102.4f), new(84.3f, 0.7f, 105f)); await Shot("2_sittalk", new(94.5f, 1.8f, 94.4f), new(92.6f, 1f, 90f)); }
        if (Wants("3_horse"))
        {
            await Put(96f, 180f, 0f);
            World.Horse.GlobalPosition = World.At(96f, 0.05f, 190f); World.Horse.Rotation = Vector3.Zero;
            Player.GetOn(World.Horse);
            for (int i = 0; i < 150; i++) { Steer(new(96f, 0f, 20f), true); await Frames(1); }
            Loose();
            Vector3 h = Local(World.Horse.GlobalPosition);
            await Shot("3_horse_behind"); await Shot("3_horse_side", h + new Vector3(4.2f, 1.6f, -1f), h + new Vector3(0f, 1.2f, 0f));
            Player.ThrowOff();
        }
        if (Wants("4_boat")) { await Put(153f, 157f, 1.5f); Player.GetOn(World.Boat); for (int i = 0; i < 150; i++) { Steer(new(140f, 0f, 120f), false); await Frames(1); } Loose(); Vector3 b = Local(World.Boat.GlobalPosition); await Shot("4_boat", b + new Vector3(-3.4f, 2.2f, -2.6f), b + new Vector3(0f, 0.5f, 0f)); Player.ThrowOff(); }
        if (Wants("5_ferry")) { await Put(121f, 96f, -1.5f); await Until(() => World.Ferry.At == null, 30f); await Frames(150); Vector3 f = Local(World.Ferry.GlobalPosition); Player.GlobalPosition = World.At(f.X + 0.5f, 0.1f, f.Z - 1f); await Frames(20); await Shot("5_ferry", new(134f, 4.5f, 108f), Local(World.Ferry.GlobalPosition) + Vector3.Up * 0.5f); }
        if (Wants("6_lift")) { await Put(200f, 150f, -1.5f); await Until(() => World.Lift.Along is > 5f and < 7f, 60f); await Shot("6_lift", new(190f, 4f, 162f), new(207f, 7f, 150f)); }
        if (Wants("7_view")) { await Put(211.5f, 110f, 1.4f, 14.2f); await Shot("7_view"); }
        if (Wants("8_camp")) { await Put(214f, 226f, -1.6f); await Shot("8_camp", new(210f, 3f, 220f), new(232f, 1f, 232f)); }
        if (Wants("9_far")) { await Put(200f, 34f, 1.6f); await Shot("9_farm", new(24f, 5f, 98f), new(44f, 2f, 84f)); }
        foreach (var segment in new[] { Segment.Dusk, Segment.Night, Segment.Morning })
        {
            if (!Wants("s_" + segment.ToString().ToLower())) continue;
            await Put(96f, 122f, 0f, 0.1f, 5);
            World.Segment = segment; await Frames(200);
            await Shot("s_" + segment.ToString().ToLower(), new(97f, 3f, 128f), new(92f, 1.5f, 100f));
        }
        if (Wants("j_"))
        {
            await Put(211.5f, 110f, 1.4f, 14.2f);
            World.OpenJournal(); World.Journal.Visible = true;
            Draw();
            await Frames(5);
            await Shot("j_journal");
            Vector3 p = Me;
            World.Journal.Visible = false;
            await Shot("j_hands", p + new Vector3(-1.9f, 1.7f, 0.8f), p + new Vector3(0f, 1.1f, 0f));
        }
    }

    // A hand's map of the river, the town and the way up
    private void Draw()
    {
        var journal = World.Journal;
        void Line(params Vector2[] at) { journal.MoveTo(at[0], false, false); foreach (var p in at) for (int i = 1; i <= 6; i++) journal.MoveTo(journal.Hand.Lerp(p, i / 6f) + new Vector2(Mathf.Sin(p.X + i * 2f), Mathf.Cos(p.Y + i)) * 1.6f, true, false); journal.MoveTo(at[^1], false, false); }
        Line(new(520, 40), new(500, 160), new(530, 300), new(505, 440), new(540, 680)); Line(new(585, 40), new(562, 160), new(592, 300), new(570, 440), new(602, 680));
        foreach (var (x, y) in new[] { (300, 220), (380, 240), (290, 330), (400, 350), (340, 430) }) { Line(new(x, y), new(x + 46, y), new(x + 46, y + 34), new(x, y + 34), new(x, y)); Line(new(x - 6, y), new(x + 23, y - 28), new(x + 52, y)); }
        Line(new(430, 300), new(505, 300)); Line(new(592, 300), new(700, 305), new(740, 380)); for (int i = 0; i < 12; i++) Line(new(740 + i * 14, 180 + i % 3 * 6), new(730 + i * 14, 215));
        Line(new(745, 380), new(752, 230)); Line(new(740, 250), new(752, 228), new(766, 250)); Line(new(800, 110), new(860, 170)); Line(new(860, 110), new(800, 170));
    }

    private async Task Film(string which) => await Task.CompletedTask;
}
