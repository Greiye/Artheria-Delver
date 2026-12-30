using System;
using Godot;
using ParkourMovement;

// The weapon that was just bought changes hands: a hand passes over it, both take hold, and it comes up off the counter into the light. The
// camera stays on the weapon. Hands are put against it by HandIK, on top of the way the player stands.
public partial class HandOver : Node3D
{
    // The pieces: each model lies along its -Z. Offset is where its middle goes sideways, and which hands hold it how far along
    public sealed record Piece(Node3D Model, float Offset, float? Right, float? Left);

    public const float Length = 5f;
    private const float Hover = 1.3f, Hold = 1.8f, Lift = 3.1f, Palm = 0.085f;

    public bool Over { get; private set; }
    public float RightGap { get; private set; } = 1f;       // how far a palm is off the weapon, metres
    public float LeftGap { get; private set; } = 1f;

    // The same with what the arm was too short for
    public float Off(bool right) => right ? RightGap + _hands.RightShort.Length() : LeftGap + _hands.LeftShort.Length();

    private DemoPlayer _player;
    private Piece[] _pieces;
    private float _thick, _gone;
    private Vector3 _table;
    private Action _then;
    private HandIK _hands;
    private Stillness _still;
    private Camera3D _camera;

    // table: where it lies, just in front of the player, who faces it. thick: half of what the hands close on
    public static HandOver Play(DemoPlayer player, Node host, Vector3 table, float thick, Action then, params Piece[] pieces)
    {
        var scene = new HandOver { Name = "HandOver", _player = player, _table = table, _thick = thick, _then = then, _pieces = pieces };
        host.AddChild(scene);
        return scene;
    }

    public override void _Ready()
    {
        TopLevel = true;
        _still = Stillness.Of(_player);
        foreach (var piece in _pieces) AddChild(piece.Model);
        ((Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0]).AddChild(_hands = new HandIK { Name = "HandOverHands" });
        AddChild(_camera = new Camera3D { Near = 0.03f, Far = _player.Camera.Camera.Far });
        Stage();
        _camera.MakeCurrent();
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_gone += (float)delta) >= Length) End();
        else Stage();
    }

    private static float Ease(float from, float to, float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp((t - from) / (to - from), 0f, 1f));

    private void Stage()
    {
        Vector3 forward = -_player.GlobalBasis.Z.Normalized(), up = Vector3.Up, right = forward.Cross(up);
        float lift = Ease(Hold, Lift, _gone), show = Ease(Lift - 0.4f, Length, _gone);
        Vector3 chest = _player.GlobalPosition + forward * 0.36f + up * 1.2f;
        Vector3 at = _table.Lerp(chest, lift) + up * Mathf.Sin(lift * Mathf.Pi) * 0.06f;
        // It turns over toward the camera on the way up, and the hands with it
        float roll = Mathf.DegToRad(50f) * lift + Mathf.DegToRad(12f) * show;
        Vector3 fingers = forward.Rotated(right, roll), away = up.Rotated(right, roll);

        float close = Ease(Hover, Hold, _gone), reach = Ease(0f, 0.7f, _gone);
        (_hands.Right.Weight, _hands.Left.Weight) = (0f, 0f);
        foreach (var piece in _pieces)
        {
            Vector3 middle = at + right * piece.Offset;
            piece.Model.GlobalTransform = new(new Basis(away.Cross(right), away, right).Orthonormalized(), middle);
            // The weapon points to the left. The right hand passes along it first, a little above
            if (piece.Right is { } r)
            {
                Vector3 pass = right * Mathf.Lerp(-0.34f, 0f, Ease(0.3f, Hover, _gone)) * (1f - close);
                RightGap = Mathf.Lerp(0.07f, 0f, close);
                _hands.Right = Grip(middle + right * r + pass + away * RightGap, reach, fingers, away, true);
            }
            if (piece.Left is { } l)
            {
                LeftGap = Mathf.Lerp(0.16f, 0f, close);
                _hands.Left = Grip(middle + right * l + away * LeftGap, Ease(0.9f, Hold, _gone), fingers, away, false);
            }
        }

        // Close on the weapon from across the counter, then back to see who has it
        float back = Ease(Hold, Length, _gone);
        Vector3 from = at + forward * Mathf.Lerp(0.42f, 0.95f, back) + right * Mathf.Lerp(0.5f, 0.28f, back) + up * Mathf.Lerp(0.5f, 0.2f, back);
        _camera.LookAtFromPosition(from, at + up * 0.05f * back);
        _camera.Fov = Mathf.Lerp(46f, 50f, back);
    }

    private HandIK.Hand Grip(Vector3 at, float weight, Vector3 fingers, Vector3 away, bool right)
        => HandIK.Palm(at - fingers * Palm + away * (_thick + 0.022f), weight, fingers, -away, right) with { Reach = 0.12f };

    public override void _Input(InputEvent e)
    {
        if (!e.IsActionPressed("ui_accept") && !e.IsActionPressed("interact") && !e.IsActionPressed("jump")) return;
        GetViewport().SetInputAsHandled();
        End();
    }

    public void End()
    {
        if (Over) return;
        GiveBack();
        QueueFree();
        _then?.Invoke();
    }

    private void GiveBack()
    {
        Over = true;
        if (IsInstanceValid(_hands)) _hands.QueueFree();
        _still.Release();
    }

    public override void _ExitTree() { if (!Over) GiveBack(); }
}
