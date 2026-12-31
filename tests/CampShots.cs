using System.Linq;
using System.Threading.Tasks;
using Godot;

// Stills of a camp: godot --path . res://tests/camp_shots.tscn -- out=/tmp/camp [tent=tent_small|tent_traveller|tent_pavilion] [from=outside|inside|stall|pitch] [at=<segment 0 to 3>]
// The camp is put in the options file before the area opens, so a version without camps can take the same picture of the empty place.
public partial class CampShots : OpenWorldProbe
{
    private static readonly Vector3 Place = new(110f, 0f, 196f);
    private static string Arg(string key, string or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? or;

    public override void _Ready()
    {
        OptionsStore.IsolateForTests("res://tests/camp_shots.tscn");
        string tent = Arg("tent", "tent_small");
        if (Arg("from", "outside") != "pitch") OptionsStore.WriteSection("camp", new() { ["tent"] = tent, ["at"] = Place, ["yaw"] = 0.5f, ["beds"] = tent });
        base._Ready();
    }

    protected override async Task Run()
    {
        string from = Arg("from", "outside");
        foreach (var layer in Map.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>()) if (from != "pitch") layer.Visible = false;
        World.Segment = (Segment)int.Parse(Arg("at", "1"));
        var turn = new Basis(Vector3.Up, 0.5f);
        Vector3 stand = from == "inside" ? Place + turn * new Vector3(0.45f, 0f, 0.2f) : from == "stall" ? new(99.6f, 0f, 118.5f) : from == "pitch" ? new(110f, 0f, 200f) : Place + turn * new Vector3(2.4f, 0f, 4.4f);
        Player.GoTo(World.GlobalPosition + stand + Vector3.Up * 0.1f, from == "stall" ? -Mathf.Pi / 2f : from == "pitch" ? 0f : 0.5f, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(10);
        await Frames(170);
        if (from == "outside")
        {
            var camera = new Camera3D { Far = 160f, Fov = 60f };
            AddChild(camera);
            camera.LookAtFromPosition(World.GlobalPosition + Place + turn * new Vector3(3.4f, 2.6f, 9.5f), World.GlobalPosition + Place + Vector3.Up * 1.3f);
            camera.MakeCurrent();
        }
        for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        DirAccess.MakeDirRecursiveAbsolute(Arg("out", "/tmp/camp"));
        GetViewport().GetTexture().GetImage().SavePng($"{Arg("out", "/tmp/camp")}/{Arg("tent", "tent_small")}-{from}-{Arg("at", "1")}.png");
    }
}
