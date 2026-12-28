using System;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Hands and body on real edges: while a hold is on, the hand is on it, whatever the height. Also the captured landing.
public partial class SurfaceLockTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        Motor.ClumsyMovement = Motor.FallDamage = Motor.AttemptBeyondSkill = Motor.LimitedGrip = Motor.UseStamina = false;
        try { await Holds(); await Landing(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Holds()
    {
        float vault = await Vault(), loose = 0f;
        Check("Speed vault: the hand is on top of the wall", vault < 0.06f, $"{vault * 100f:0} cm off");
        _player.Animator.SurfaceLock = false;
        loose = await Vault();
        _player.Animator.SurfaceLock = true;
        Check("The body is what brings it there", loose > vault + 0.1f, $"{loose * 100f:0} cm off without");

        await Place(new Vector3(13f, 0.05f, -18.6f), 12, 0f);
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 90 && !Motor.IsHanging; i++) await Frames(1);
        Input.ActionRelease("forward");
        float hang = await Worst(60, () => Motor.IsHanging);
        Check("Hanging: both hands on the edge", Motor.IsHanging && hang < 0.04f, $"{hang * 100f:0} cm off");
        await Tap("jump");
        for (int i = 0; i < 120 && Motor.IsOnLedge; i++) await Frames(1);
        await Frames(30);
        Vector3 off = _player.Visual.Position with { Y = 0f };
        Check("Let go, the body goes back to where it belongs", off.Length() < 0.03f, $"{off.Length() * 100f:0} cm off");
    }

    // The furthest the hand is from its place on the wall in the middle of the hold
    private async Task<float> Vault()
    {
        await Place(new Vector3(-29.5f, 0.05f, 26f), 8, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 90 && _player.GlobalPosition.X < -26.3f; i++) await Frames(1);
        await Tap("jump");
        for (int i = 0; i < 60 && !(Motor.IsVaulting && Motor.VaultProgress > 0.42f); i++) await Frames(1);
        bool speed = Motor.Vault == VaultKind.Speed;
        float worst = await Worst(40, () => Motor.IsVaulting && Motor.VaultProgress < 0.6f);
        Input.ActionRelease("forward");
        await Frames(40);
        return speed ? worst : float.MaxValue;
    }

    private async Task<float> Worst(int frames, Func<bool> during)
    {
        float worst = 0f;
        var ik = _player.Animator.Hands.Ik;
        for (int i = 0; i < frames && during(); i++)
        {
            await Frames(1);
            if (ik.Left.Weight > 0.95f) worst = Mathf.Max(worst, ik.LeftShort.Length());
            if (ik.Right.Weight > 0.95f) worst = Mathf.Max(worst, ik.RightShort.Length());
        }
        return worst;
    }

    private async Task Landing()
    {
        async Task<bool> Lands(bool walkOff)
        {
            await Place(new Vector3(20f, 0.05f, 20f), 8, 0f);
            await Tap("jump");
            bool seen = false;
            for (int i = 0; i < 150 && !seen; i++) { await Frames(1); seen = _player.Animator.Current == "land"; }
            if (!walkOff) return seen;
            Input.ActionPress("forward");
            await Frames(20);
            Input.ActionRelease("forward");
            return seen && _player.Animator.Current != "land";
        }
        Check("A standing jump comes down into the captured landing", await Lands(false), _player.Animator.Current);
        Check("Moving off cuts it short", await Lands(true), _player.Animator.Current);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }

    private async Task Place(Vector3 at, int rating, float yaw)
    {
        foreach (string a in new[] { "forward", "jump" }) Input.ActionRelease(a);
        Motor.Agility.Rating = rating;
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (new Vector3(0f, yaw, 0f), at, Vector3.Zero);
        Motor.CancelAll();
        await Frames(20);
    }

    private void Check(string what, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}: {detail}");
    }
}
