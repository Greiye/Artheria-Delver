using System.Threading.Tasks;
using Godot;

// The skill tree on film: the whole of it, in on the middle, along to the classes, and a few tooltips. The same mouse and keys in any version of it.
// Run: godot --write-movie tree.avi --fixed-fps 30 --resolution 1280x720 --path . res://tests/tree_film.tscn
public partial class TreeFilm : Node
{
    private Vector2 _at;

    public override async void _Ready()
    {
        var tree = GD.Load<PackedScene>("res://demo/skilltree/skill_tree.tscn").Instantiate<Control>();
        AddChild(tree);
        Vector2 middle = GetViewport().GetVisibleRect().Size / 2f + new Vector2(0f, -3f), side = middle + new Vector2(0f, -215f);
        await Move(middle, 1); await Frames(45);
        await Wheel(true, 6); await Frames(50);
        await Wheel(false, 8); await Frames(20);
        await Move(side, 15); await Wheel(true, 10); await Frames(20);
        foreach (var by in new Vector2[] { new(-150f, 40f), new(110f, -30f), new(180f, 60f) }) { await Move(side + by, 14); await Frames(26); }
        foreach (var key in new[] { Key.Right, Key.Right, Key.Down, Key.Left }) { await Press(key); await Frames(28); }
        // A lesson, and what it opens
        await Press(Key.T); await Frames(15);
        await Press(Key.Enter); await Frames(20);
        foreach (var key in new[] { Key.Up, Key.Left, Key.Right, Key.Right, Key.Down }) { await Press(key); await Press(Key.Enter); await Frames(18); }
        await Press(Key.Key0); await Frames(45);
        GetTree().Quit();
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private void Send(InputEvent e) => GetViewport().PushInput(e, true);

    private async Task Move(Vector2 to, int frames)
    {
        Vector2 from = _at;
        for (int i = 1; i <= frames; i++)
        {
            Vector2 next = from.Lerp(to, i / (float)frames);
            Send(new InputEventMouseMotion { Position = next, GlobalPosition = next, Relative = next - _at });
            _at = next;
            await Frames(1);
        }
    }

    private async Task Wheel(bool up, int notches)
    {
        for (int i = 0; i < notches; i++)
        {
            Send(new InputEventMouseButton { ButtonIndex = up ? MouseButton.WheelUp : MouseButton.WheelDown, Pressed = true, Position = _at, GlobalPosition = _at });
            await Frames(3);
        }
    }

    private async Task Press(Key key)
    {
        Send(new InputEventKey { Keycode = key, Pressed = true }); await Frames(2);
        Send(new InputEventKey { Keycode = key }); await Frames(2);
    }
}
