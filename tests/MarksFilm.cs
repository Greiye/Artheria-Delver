using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Pictures and clips of what shows on a body: wounds, mud, water and the folds of clothes. Runs on older versions too, for the picture before.
//   godot --path . res://tests/marks_film.tscn -- out=<folder>             stills
//   godot --path . --write-movie x.avi res://tests/marks_film.tscn -- film   the moves, for a clip
//   ... -- bench                                                            time of a frame with 24 soldiers
public partial class MarksFilm : Node3D
{
    private Camera3D _eye;
    private string _out = "";
    private Node3D _kori;
    private Skeleton3D _bones;
    private AnimationPlayer _anim;
    private Combatant _self;
    private CharacterBody3D _stand;

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        _out = args.FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "";
        Wounds.Roll = () => 0.99f;
        AddChild(new WorldEnvironment { Environment = new Environment { BackgroundMode = Environment.BGMode.Color, BackgroundColor = new(0.45f, 0.5f, 0.56f), AmbientLightSource = Environment.AmbientSource.Color, AmbientLightColor = new(0.8f, 0.85f, 0.95f), AmbientLightEnergy = 0.6f } });
        AddChild(new DirectionalLight3D { RotationDegrees = new(-40f, 150f, 0f), LightEnergy = 1.1f, ShadowEnabled = true });
        var floor = new StaticBody3D();
        floor.AddToGroup("ground");
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(80f, 1f, 80f) }, Position = Vector3.Down * 0.5f });
        floor.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(80f, 80f) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new(0.38f, 0.33f, 0.26f) } });
        AddChild(floor);
        AddChild(_eye = new Camera3D { Fov = 24f });
        if (args.Contains("bench")) { await Bench(); GetTree().Quit(); return; }
        Kori();
        if (args.Contains("film")) await Film(); else await Stills();
        GetTree().Quit();
    }

    private async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    private async System.Threading.Tasks.Task Shot(string name)
    {
        await Frames(3);
        if (_out != "") GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
    }

    private void Look(Vector3 from, Vector3 at) => _eye.LookAtFromPosition(from, at);

    private void Kori()
    {
        _stand = new CharacterBody3D();
        AddChild(_stand);
        _stand.AddChild(_self = new Combatant { IsPlayer = true });
        _stand.AddChild(_kori = GD.Load<PackedScene>("res://demo/models/kori.glb").Instantiate<Node3D>());
        _kori.Scale = Vector3.One * (1.8f / 2.79f);
        _kori.RotationDegrees = Vector3.Up * 180f;
        Outfits.Wear(_kori, Outfit.Fitted, 1, 4, null);
        _bones = (Skeleton3D)_kori.FindChildren("*", "Skeleton3D", true, false)[0];
        _anim = (AnimationPlayer)_kori.FindChildren("*", "AnimationPlayer", true, false)[0];
        typeof(Outfits).GetMethod("Chart")?.Invoke(null, null);        // older versions have none
        WoundMarks.On(_self, _bones);
        StatusLook.On(_self);
        _anim.Play("idle");
    }

    private CombatDummy Soldier(Vector3 at, DummyMode mode = DummyMode.Idle)
    {
        var foe = new CombatDummy { Mode = mode, Position = at, AttackEvery = 999f };
        AddChild(foe);
        return foe;
    }

    private static void Strike(Combatant who, Vector3 at, float damage, bool cuts = false, Vector3? along = null, bool kick = false) =>
        who.Take(new HitInfo { Damage = damage, Direction = -who.Facing, Path = -who.Facing, At = at, Cuts = cuts, Along = along, NeverKills = true, Kick = kick });

    private async System.Threading.Tasks.Task Stills()
    {
        if (OS.GetCmdlineUserArgs().Contains("soldiers")) goto soldiers;
        // KORI's face: one, three, six punches, a cut, and healed
        Vector3 cheek = Vector3.Up * 1.6f + _self.Facing * 0.12f + Vector3.Left * 0.05f;
        Look(_self.Facing * 1.3f + Vector3.Up * 1.62f, Vector3.Up * 1.6f);
        for (int i = 1; i <= 6; i++) { Strike(_self, cheek, 6f); if (i is 1 or 3 or 6) { await Frames(20); await Shot($"face-{i}"); } }
        _self.Wounds.Mend(5f); await Frames(20); await Shot("face-healing");
        _self.Wounds.Reset(); _self.Heal(999f); await Frames(20);
        Strike(_self, Vector3.Up * 1.58f + _self.Facing * 0.12f, 10f, true, new Vector3(1f, 0.5f, 0f)); await Frames(20); await Shot("face-cut");
        _self.Wounds.Reset(); await Frames(20); await Shot("face-scar");
        // Hair: blood from the brow, soaked, then dirt from a roll
        Look(_self.Facing * 1.5f + new Vector3(0.9f, 1.85f, 0f), Vector3.Up * 1.62f);
        await Shot("hair");
        Strike(_self, Vector3.Up * 1.68f + _self.Facing * 0.12f, 14f, true); await Frames(40);
        for (int i = 0; i < 30; i++) { _self.Soak(); await Frames(1); }
        await Shot("hair-wet");
        if (OS.GetCmdlineUserArgs().Contains("face")) return;
        soldiers:
        _stand.Visible = false;

        var a = Soldier(new(-1.5f, 0f, 0f)); var b = Soldier(new(-0.5f, 0f, 0f)); var c = Soldier(new(0.5f, 0f, 0f)); var d = Soldier(new(1.5f, 0f, 0f));
        await Frames(20);
        void Pair(float x, float side = -1f, float y = 0.95f) => Look(new(x, y + 0.3f, 4.6f * side), new(x, y, 0f));
        Vector3 Chest(CombatDummy f, float x = 0f, float y = 1.25f) => f.GlobalPosition + new Vector3(x, y, -0.14f);
        for (int i = 0; i < 2; i++) Strike(a.Combatant, Chest(a), 10f);
        for (int i = 0; i < 7; i++) Strike(b.Combatant, Chest(b), 10f);
        Wounds.Roll = () => 0.3f;
        Strike(c.Combatant, Chest(c, 0f, 1.3f), 16f, true, new Vector3(1f, -0.6f, 0f));
        Strike(d.Combatant, Chest(d, 0f, 1.3f), 16f, true, new Vector3(1f, -0.6f, 0f));
        Strike(d.Combatant, Chest(d, 0f, 1.28f), 16f, true, new Vector3(1f, -0.5f, 0f));
        Strike(d.Combatant, d.GlobalPosition + new Vector3(0.1f, 0.6f, -0.1f), 14f, true);
        Wounds.Roll = () => 0.99f;
        await Frames(50);
        Pair(-1f); await Shot("soldiers-blows");
        Pair(1f); await Shot("soldiers-cuts");
        await Frames(150);
        Pair(1f); await Shot("soldiers-cuts-later");
        Look(new(1.3f, 1.35f, -1.7f), new(1f, 1.15f, 0f)); await Shot("torn-close");
        foreach (var f in new[] { c, d }) f.Combatant.Wounds.Reset();
        await Frames(20); await Shot("torn-healed");
        foreach (var f in new[] { a, b, c, d }) { f.Combatant.Raise(); f.Combatant.Wounds.Reset(); }
        PlateArmor.Wear((Skeleton3D)a.FindChildren("*", "Skeleton3D", true, false)[0]);
        await Frames(20);
        for (int i = 0; i < 5; i++) Strike(a.Combatant, Chest(a, 0.08f, 1.02f), 10f);
        Strike(a.Combatant, Chest(a, -0.05f, 1.1f), 16f, true, new Vector3(1f, -0.6f, 0f));
        await Frames(10);
        Look(new(-1.5f, 1.3f, -2.6f), new(-1.5f, 1.1f, 0f)); await Shot("armor-hit");
        foreach (var f in new[] { a, d }) { f.Combatant.Floored = 2f; f.Combatant.Stunned = 2f; }
        b.Combatant.Soak(); c.Combatant.Floored = 2.5f; c.Combatant.Stunned = 2.5f;
        await Frames(6);
        Pair(0f); await Shot("wet-and-falling");
        b.Combatant.Soak();
        await Frames(260);
        Look(new(-1.5f, 1.3f, 3.4f), new(-1.5f, 0.95f, 0f)); await Shot("armor-muddy-behind");
        b.Combatant.Soak();
        Pair(0f, 1f); await Shot("wet-and-muddy-behind");
        foreach (var f in new[] { a, b, c, d }) f.Visible = false;
        _stand.Visible = true;
    }

    // The same moves from the front and from behind
    private async System.Threading.Tasks.Task Film()
    {
        _self.Wounds.Reset();
        foreach (var (clip, seconds, turn, high, far) in new[] { ("crouch_walk", 2.4f, 0.7f, 0.65f, 4.2f), ("sprint", 1.5f, 2.5f, 0.95f, 5.6f), ("karate_front_kick", 1.5f, 0.9f, 0.95f, 5.8f), ("ledge_climb", 1.5f, 2.6f, 1.1f, 5.8f) })
        {
            _anim.Play(clip);
            _anim.Advance(0f);
            for (int i = 0; i < seconds * 30f; i++)
            {
                Vector3 hips = _bones.GlobalTransform * _bones.GetBoneGlobalPose(_bones.FindBone(_bones.GetBoneName(0))).Origin;
                Look(new Vector3(hips.X, high + 0.3f, hips.Z) + Vector3.Forward.Rotated(Vector3.Up, turn) * far, new(hips.X, high, hips.Z));
                await Frames(1);
            }
        }
    }

    private async System.Threading.Tasks.Task Bench()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Look(new(0f, 3f, -9f), new(0f, 0.9f, 0f));
        var all = Enumerable.Range(0, 24).Select(i => Soldier(new((i % 8 - 3.5f) * 0.9f, 0f, (i / 8) * 1.5f))).ToArray();
        await Frames(20);
        async System.Threading.Tasks.Task Time(string what)
        {
            await Frames(8);
            ulong t = Time_();
            await Frames(40);
            GD.Print($"BENCH {what}: {(Time_() - t) / 40000f:0.0} ms a frame, {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.00} ms of it scripts, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draws");
        }
        static ulong Time_() => Godot.Time.GetTicksUsec();
        await Time("unhurt");
        Wounds.Roll = () => 0.3f;
        foreach (var f in all) for (int i = 0; i < 4; i++) Strike(f.Combatant, f.GlobalPosition + new Vector3((i - 1.5f) * 0.06f, 1.1f + i * 0.08f, -0.14f), 12f, i > 1, i > 1 ? Vector3.Right : null);
        await Time("hurt four times each");
        foreach (var f in all) f.Combatant.Soak();
        await Time("hurt and wet");
    }
}
