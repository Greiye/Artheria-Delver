using System;
using System.Linq;
using Godot;
using ParkourMovement;

// The player sits by the camp for as long as they like, while the camera goes slowly round them. Any of the usual buttons, or a fight that
// comes near, ends it.
public partial class CampSeat : Node3D
{
    private static readonly string[] Ends = ["ui_accept", "ui_cancel", .. new[] { DemoPlayer.InteractAction, "jump", "forward", "backward", "left", "right" }.Select(a => ButtonMap.Id(a).ToString())];
    private const float Hips = 0.87f, Deaf = 0.3f, Round = 0.05f, Far = 4.2f;     // m of a standing player; s; radians a second; m

    public DemoPlayer Player { get; init; }
    public Node3D Seat { get; init; }               // faces along its -Z
    public float High { get; init; }
    public Func<bool> Hurry { get; init; }
    public Action Then { get; init; }
    public bool Backed { get; init; }               // it has a back, so there is one way to sit on it

    private Stillness _still;
    private Camera3D _camera;
    private Vector3 _stood;
    private float _gone, _angle, _check;
    private bool _over;

    public override void _Ready()
    {
        _still = Stillness.Of(Player);
        _stood = Player.GlobalPosition;
        var body = (AnimationPlayer)Player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        var skeleton = (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        var library = body.GetAnimationLibrary("");
        if (!library.HasAnimation("sit_bench")) library.AddAnimation("sit_bench", PoseClips.AboutTown("sit_bench", skeleton, body.GetNode(body.RootNode).GetPathTo(skeleton)));
        // To the side of it they came from
        Vector3 way = (_stood - Seat.GlobalPosition) with { Y = 0f }, face = -Seat.GlobalBasis.Z;
        if (!Backed && way.Dot(face) < 0f) face = -face;
        Player.Rotation = new(0f, Mathf.Atan2(-face.X, -face.Z), 0f);
        Player.GlobalPosition = Seat.GlobalPosition + Vector3.Down * (Hips - High) + face * 0.04f;
        body.SpeedScale = 1f;
        body.Play("sit_bench", 0.35f);
        AddChild(_camera = new Camera3D { TopLevel = true, Fov = 55f, Far = Player.Camera.Camera.Far, Environment = Player.Camera.Camera.Environment });
        _angle = Mathf.Atan2(face.X, face.Z) + 0.7f;
        Film();
        _camera.MakeCurrent();
        var words = new CanvasLayer { Layer = 60 };
        AddChild(words);
        var up = new Label { Text = $"[{MoveList.ButtonFor(DemoPlayer.InteractAction, Input.GetConnectedJoypads().Count > 0)}] Stand up", HorizontalAlignment = HorizontalAlignment.Right };
        up.AddThemeFontSizeOverride("font_size", 20);
        up.AddThemeConstantOverride("outline_size", 6);
        up.AddThemeColorOverride("font_outline_color", Colors.Black);
        words.AddChild(up);
        up.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomRight, Control.LayoutPresetMode.Minsize, 28);
        (up.GrowHorizontal, up.GrowVertical) = (Control.GrowDirection.Begin, Control.GrowDirection.Begin);
    }

    private void Film()
    {
        Vector3 middle = Seat.GlobalPosition + Vector3.Up * 0.85f, way = new Vector3(Mathf.Sin(_angle), 0.28f, Mathf.Cos(_angle)).Normalized();
        var ray = PhysicsRayQueryParameters3D.Create(middle, middle + way * Far, 1, [Player.GetRid(), .. Seat.FindChildren("*", "CollisionObject3D", true, false).Select(b => ((CollisionObject3D)b).GetRid())]);
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
        float free = hit.Count > 0 ? Mathf.Max(middle.DistanceTo(hit["position"].AsVector3()) - 0.3f, 1.2f) : Far;
        _camera.LookAtFromPosition(middle + way * free, middle);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_over) return;
        _gone += (float)delta;
        _angle += Round * (float)delta;
        Player.Visual.Position = Player.Visual.Position.MoveToward(Vector3.Zero, 0.6f * (float)delta);
        Film();
        if ((_check -= (float)delta) < 0f) { _check = 0.5f; if (!Player.Classes.Self.IsAlive || Hurry?.Invoke() == true) StandUp(); }
    }

    public override void _Input(InputEvent e)
    {
        if (_over || _gone < Deaf || !Ends.Any(a => e.IsActionPressed(a))) return;
        GetViewport().SetInputAsHandled();
        StandUp();
    }

    public void StandUp()
    {
        if (_over) return;
        GiveBack();
        QueueFree();
        Then?.Invoke();
    }

    private void GiveBack()
    {
        _over = true;
        if (!IsInstanceValid(Player)) return;
        Player.GlobalPosition = _stood;
        _still.Release();
    }

    public override void _ExitTree() { if (!_over) GiveBack(); }
}
