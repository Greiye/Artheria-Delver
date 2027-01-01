using System.Linq;
using System.Threading.Tasks;
using Godot;

// Stills of a camp: godot --path . res://tests/camp_shots.tscn -- out=/tmp/camp [tent=tent_small|tent_traveller|tent_pavilion] [from=outside|looked|inside|above|furnish|yard|seat|morning|stall|pitch|work] [yard=<CampYard.Text>] [decor=<TentDecor.Text>] [at=<segment 0 to 3>]
// from=work is for a clip: the tent is pitched and packed up again. It prints the FILM line tools/film.sh looks for; stills=<seconds> saves pictures on the way.
// The camp is put in the options file before the area opens, so a version without camps can take the same picture of the empty place.
public partial class CampShots : OpenWorldProbe
{
    private static readonly Vector3 Place = new(110f, 0f, 196f);
    private static string Arg(string key, string or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? or;

    public override void _Ready()
    {
        OptionsStore.IsolateForTests("res://tests/camp_shots.tscn");
        string tent = Arg("tent", "tent_small");
        if (Arg("from", "outside") is not ("pitch" or "work")) OptionsStore.WriteSection("camp", new() { ["tent"] = tent, ["at"] = Place, ["yaw"] = 0.5f, ["beds"] = tent, ["decor"] = $"{tent}={Arg("decor", "")}", ["yard"] = $"{tent}={Arg("yard", "")}" });
        else OptionsStore.WriteSection("camp", new() { ["tent"] = "", ["beds"] = tent });
        base._Ready();
    }

    protected override async Task Run()
    {
        string from = Arg("from", "outside");
        if (from == "outside") Camp.LookReach = 0f;     // whole
        foreach (var layer in Map.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>()) if (from != "pitch") layer.Visible = false;
        World.Segment = (Segment)int.Parse(Arg("at", "1"));
        var turn = new Basis(Vector3.Up, 0.5f);
        Vector3 stand = from is "inside" or "above" or "furnish" or "morning" ? Place + turn * new Vector3(0.45f, 0f, 0.2f) : from == "stall" ? new(99.6f, 0f, 118.5f) : from is "pitch" or "work" ? new(110f, 0f, 200f) : Place + turn * new Vector3(2.4f, 0f, 4.4f);
        Player.GoTo(World.GlobalPosition + stand + Vector3.Up * 0.1f, from == "stall" ? -Mathf.Pi / 2f : from is "pitch" or "work" ? 0f : 0.5f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(10);
        await Frames(170);
        if (from == "work") { await Work(Arg("tent", "tent_small")); return; }
        if (from is "outside" or "looked")
        {
            var camera = new Camera3D { Far = 160f, Fov = 60f };
            AddChild(camera);
            camera.LookAtFromPosition(World.GlobalPosition + Place + turn * new Vector3(3.4f, 2.6f, 9.5f), World.GlobalPosition + Place + Vector3.Up * 1.3f);
            camera.MakeCurrent();
        }
        if (from == "morning") { World.Camp.Sleep(); await Frames(190); }
        if (from == "yard") { World.Camp.Decorate(); await Frames(30); }
        if (from == "seat") { World.Camp.Sit((Node3D)World.Camp.Yard.FindChild("log", true, false)); await Frames(60); }
        if (from is "above" or "furnish") await Furnish(from == "furnish");
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        DirAccess.MakeDirRecursiveAbsolute(Arg("out", "/tmp/camp"));
        GetViewport().GetTexture().GetImage().SavePng($"{Arg("out", "/tmp/camp")}/{Arg("tent", "tent_small")}-{from}-{Arg("at", "1")}.png");
    }

    // The camp's own view for it, with its list or without. By name, so a version without one leaves the view as it is
    private async Task Furnish(bool list)
    {
        World.Camp.Call("Furnish");
        if (World.Camp.GetNodeOrNull<CanvasLayer>("DecorScreen") is not { } screen) return;
        if (!list) screen.Visible = false;
        else if (Arg("pick", "") is { Length: > 0 } pick) screen.Call("PickNamed", pick);
        await Frames(30);
    }

    private async Task Work(string tent)
    {
        var camp = World.Camp;      // "Busy" goes by name, so a version where the tent just appears can be filmed too
        int from = Engine.GetFramesDrawn();
        float every = float.Parse(Arg("stills", "0"));
        int shot = 0;
        async Task Watch(string what, float least)
        {
            for (int i = 0; (camp.Get("Busy").AsBool() || i < least * 60f) && i < 60 * 150; i++)
            {
                await Frames(1);
                if (every <= 0f || i % (int)(every * 60f) != 0) continue;
                DirAccess.MakeDirRecursiveAbsolute(Arg("out", "/tmp/camp"));
                GetViewport().GetTexture().GetImage().SavePng($"{Arg("out", "/tmp/camp")}/{what}-{shot++:000}.png");
            }
        }
        if (TentKind.Named(tent).Pavilion) World.Wagon.GlobalPosition = Player.GlobalPosition + new Vector3(6.5f, 0.3f, -3f);
        else { Player.Pocket(PackKind.Named("backpack")); Player.Pocket(PackKind.Named(tent)); }
        await Frames(5);
        GD.Print($"begin: {camp.Begin(TentKind.Named(tent)) ?? "ok"}");
        await Watch("place", 1f);
        GD.Print($"place: {camp.Trouble}");
        ulong began = Engine.GetPhysicsFrames();
        camp.Pitch();
        await Watch("pitch", 1.5f);
        GD.Print($"pitched in {(Engine.GetPhysicsFrames() - began) / 60f:0.0} s");
        began = Engine.GetPhysicsFrames();
        camp.PackUp();
        await Watch("pack", 1.5f);
        GD.Print($"packed in {(Engine.GetPhysicsFrames() - began) / 60f:0.0} s");
        GD.Print($"FILM {from} {Engine.GetFramesDrawn()}");
    }
}
