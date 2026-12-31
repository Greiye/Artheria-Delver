using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// The player's own camera on people in the campaign: how big they stand in the picture from each view.
//   SIZE=1280x720 FPS=30 tools/film.sh camera_film npc /tmp/out     clip and stills. stills = only the stills
public partial class CameraFilm : Node
{
    private DemoPlayer _p;
    private DelveIntro _intro;
    private string _out;
    private bool _quick;

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Stand(Vector3 at, CameraView view)
    {
        _p.GoTo(DelveIntro.Site + at, Mathf.Pi, 8);
        _p.Camera.View = view;
        await Frames(60);
    }

    // Share of the picture's height from the feet to the top of the head
    private float Share(Node3D who)
    {
        var lens = _p.Camera.Camera;
        return (lens.UnprojectPosition(who.GlobalPosition).Y - lens.UnprojectPosition(who.GlobalPosition + Vector3.Up * 1.75f).Y) / GetViewport().GetVisibleRect().Size.Y;
    }

    private async Task Still(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
        var talker = _intro.GetChildren().OfType<Townsfolk>().Where(t => t.Called != null && _p.Camera.Camera.IsPositionInFrustum(t.GlobalPosition + Vector3.Up)).MinBy(t => t.GlobalPosition.DistanceTo(_p.GlobalPosition));
        GD.Print($"{name}: lens {_p.Camera.Camera.Fov:0}, {_p.Camera.Arm.GetHitLength():0.0} m back, player {Share(_p):P0}, {talker.Called} {talker.GlobalPosition.DistanceTo(_p.GlobalPosition):0.0} m off {Share(talker):P0}");
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        _out = args.FirstOrDefault(a => a.StartsWith("out="))?[4..] ?? "/tmp/film";
        _quick = args.Contains("stills");
        GD.Seed(7);
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _p = map.GetNode<DemoPlayer>("Player");
        _p.Enemies = false;
        await Frames(5);
        Chapter1.Open(_p);
        await Frames(10);
        _intro = map.GetNode<DelveIntro>("DelveIntro");
        _intro.Shot.End();
        await Frames(30);
        foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Visible = false;

        await Stand(new(2.2f, 0.1f, 5f), CameraView.ThirdPerson);
        int from = Engine.GetFramesDrawn();
        await Still("street-third");
        if (!_quick) { await Frames(40); Input.ActionPress("forward"); await Frames(35); Input.ActionRelease("forward"); await Frames(60); }
        _p.Camera.View = CameraView.OverShoulder;
        await Frames(60);
        await Still("street-shoulder");
        if (!_quick) await Frames(50);
        await Stand(new(-3f, 0.1f, 64f), CameraView.ThirdPerson);
        await Still("tavern-third");
        if (!_quick) { Input.ActionPress("forward"); await Frames(60); Input.ActionRelease("forward"); await Frames(30); }
        _p.Camera.View = CameraView.OverShoulder;
        await Frames(60);
        await Still("tavern-shoulder");
        if (!_quick) await Frames(40);
        GD.Print($"FILM {from} {Engine.GetFramesDrawn()}");
        GetTree().Quit();
    }
}
