using System.Threading.Tasks;
using Godot;

// The pack in use, for a clip: armor dragged onto the character with the mouse, taken off again.
// godot --fixed-fps 30 --write-movie /tmp/pack.avi --path . res://tests/pack_film.tscn
public partial class PackFilm : Node
{
    private Vector2 _mouse;
    private PackView _view;

    public override async void _Ready()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        var player = map.GetNode<DemoPlayer>("Player");
        player.Enemies = false;
        await Frames(10);
        foreach (string id in new[] { "backpack", "sword", "axe", "halberd", "orb_sonar", "orb_lidar", "leather_suit", "plate_suit", "plate_helmet" }) player.Pocket(PackKind.Named(id));
        _view = PackScreen.Open(player).View;
        await Frames(30);
        Vector2 On(string id) => _view.Middle(player.Pack.Find(id).Value.At + Vector2I.Down);
        Vector2 body = _view.Middle(new(-1, 2)), head = _view.Middle(new(-1, 0));
        await Drag(On("leather_suit"), body);
        await Drag(On("plate_suit"), body);
        await Drag(On("plate_helmet"), body);
        await Drag(head, _view.Middle(new(8, 0)));
        await Frames(30);
        GetTree().Quit();
    }

    private async Task Drag(Vector2 from, Vector2 to)
    {
        await Glide(from, 15);
        await Frames(12);
        Click(true);
        await Glide(to, 30);
        await Frames(22);
        Click(false);
        await Frames(75);
    }

    private void Click(bool down) => Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = _mouse, GlobalPosition = _mouse });

    private async Task Glide(Vector2 to, int frames)
    {
        Vector2 from = _mouse;
        for (int i = 1; i <= frames; i++)
        {
            _mouse = from.Lerp(to, Mathf.SmoothStep(0f, 1f, i / (float)frames));
            Input.ParseInputEvent(new InputEventMouseMotion { Position = _mouse, GlobalPosition = _mouse });
            await Frames(1);
        }
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}
