using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The same moves and cameras every time, for before and after clips: a tapped throw, a fully charged one, then a knife caught out of the air at full and at quarter speed.
//   xvfb-run -a godot --path . --rendering-method mobile --resolution 960x540 --fixed-fps 30 --write-movie /tmp/throw.avi res://tests/throw_capture.tscn
public partial class ThrowCapture : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _player;
    private Node3D _scene;
    private Label _caption;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        var layer = new CanvasLayer { Layer = 50 };
        AddChild(layer);
        layer.AddChild(_caption = new Label { Position = new(24f, 470f) });
        _caption.AddThemeFontSizeOverride("font_size", 26);
        _caption.AddThemeConstantOverride("outline_size", 6);
        _caption.AddThemeColorOverride("font_outline_color", Colors.Black);
        await Beats(2);
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventKey { Keycode = Key.H, PhysicalKeycode = Key.H, Pressed = down });     // the text over the view
        await Beats(2);
        (_player.UseFamiliarity, _player.Enemies, _player.Motor.ClumsyMovement) = (false, false, false);

        foreach (var (held, says) in new[] { (0.1f, "Tapped throw"), (1.3f, "Attack held: full charge") })
        {
            await Stand();
            _caption.Text = says;
            _player.PropHands.Take(Prop.Spawn(_scene, PropKind.Bottle, Open + new Vector3(0.7f, 0f, 0f)));
            await Seconds(0.5f);
            Input.ActionPress("aim"); await Seconds(0.3f);
            Input.ActionPress("attack"); await Seconds(held);
            Input.ActionRelease("attack"); Input.ActionRelease("aim");
            await Seconds(1.1f);
        }

        var side = new Camera3D { Fov = 48f };
        _scene.AddChild(side);
        side.LookAtFromPosition(Open + new Vector3(2.7f, 1.5f, -1.7f), Open + new Vector3(0.1f, 1.1f, -1.3f));
        var theirs = new ParkourWeapons.ParkourWeapons { Motor = _player.Motor, Skeleton = _player.Weapons.Skeleton, Camera = _player.Weapons.Camera, ProcessMode = ProcessModeEnum.Disabled };
        _scene.AddChild(theirs);
        foreach (float pace in new[] { 1f, 0.25f })
        {
            await Stand();
            _caption.Text = pace < 1f ? "Knife caught, quarter speed" : "Knife caught";
            side.MakeCurrent();
            await Seconds(0.5f);
            var facing = _player.Classes.Self.Facing;
            Engine.TimeScale = pace;
            var knife = new ThrownKnife { Owner_ = theirs, Item = theirs.Pick(Weapon.Knife), Velocity = -facing * 14f + Vector3.Up * 2f, Position = _player.GlobalPosition + facing * 6f + Vector3.Up * 1.1f };
            _scene.AddChild(knife);
            for (int i = 0; i < 240 && _player.PropHands.IncomingKnife() == null; i++) await Beats(1);
            Input.ActionPress("attack"); await Beats(2); Input.ActionRelease("attack");
            await Seconds(0.9f);
            Engine.TimeScale = 1f;
        }
        GetTree().Quit();
    }

    private async Task Stand()
    {
        _player.Weapons.Draw(Weapon.None);
        if (_player.PropHands.Held != null) _player.PropHands.PutDown();
        foreach (var node in _scene.GetChildren()) if (node is Prop prop) prop.QueueFree();
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        _player.Camera.ResetPitch();
        await Beats(3);
    }

    // Of the game's own time
    private async Task Seconds(float left) { while (left > 0f) { await Beats(1); left -= (float)GetPhysicsProcessDeltaTime(); } }
    private async Task Beats(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}
