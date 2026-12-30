using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Climbing up from a hang and down into one, bone by bone: hands on the edge, legs out of the wall, limbs clear of each other
public partial class ClimbUpTest : Node
{
    private DemoPlayer _player;
    private Skeleton3D _sk;
    private int _n, _failed;
    private float _hands, _legs, _fold = 180f, _arms = 1f;
    private string _which = "", _pair = "";
    private ParkourMotor Motor => _player.Motor;
    private readonly Dictionary<string, int> _bones = [];
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Tap(string a, int n = 3) { Input.ActionPress(a); await Frames(n); Input.ActionRelease(a); }
    private Vector3 At(string n)
    {
        if (!_bones.TryGetValue(n, out int b)) _bones[n] = b = Enumerable.Range(0, _sk.GetBoneCount()).First(i => _sk.GetBoneName(i).EndsWith(n));
        return _sk.GlobalTransform * _sk.GetBoneGlobalPose(b).Origin;
    }
    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate(); AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player"); await Frames(3); _player.Enemies = false;
        Motor.ClumsyMovement = Motor.FallDamage = Motor.AttemptBeyondSkill = Motor.LimitedGrip = Motor.UseStamina = false;
        _sk = _player.Weapons.Skeleton;
        if (OS.GetCmdlineUserArgs().Contains("plain")) foreach (var c in _sk.GetChildren().OfType<ClimbPose>()) c.Active = false;   // to compare with the clip alone
        _sk.SkeletonUpdated += Look;
        Motor.Agility.Rating = 12; _player.GlobalPosition = new(13f, 0.05f, -18.6f); _player.Rotation = Vector3.Zero; await Frames(25);
        Input.ActionPress("forward"); await Tap("jump");
        for (int i = 0; i < 90 && !Motor.IsHanging; i++) await Frames(1);
        Input.ActionRelease("forward"); await Frames(40);
        Check("Hangs", Motor.IsHanging);
        await Tap("jump"); await Frames(110);
        Judge("Climbing up");

        // And down over an edge into a hang
        _player.GlobalPosition = new(-15.4f, 4.05f, -14f); _player.Rotation = new(0f, -Mathf.Pi / 2f, 0f); await Frames(25);
        Input.ActionPress("forward"); await Frames(12); await Tap("slide");
        Input.ActionRelease("forward"); await Frames(110);
        Check("Hangs again", Motor.IsHanging);
        Judge("Climbing down");

        GD.Print(_failed == 0 ? "ALL PASSED" : $"{_failed} FAILED"); GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok, string detail = "") { if (!ok) _failed++; GD.Print($"{(ok ? "PASS" : "FAIL")} {what} {detail}"); }

    private void Judge(string what)
    {
        Check($"{what}: seen", _n > 30, $"{_n} frames");
        Check($"{what}: hands stay on the edge", _hands < 0.05f, $"{_hands * 100:0} cm off at most");
        Check($"{what}: legs stay out of the wall", _legs < 0.02f, $"{_legs * 100:0} cm in at most, {_which}");
        Check($"{what}: thighs stay off the chest", _fold > 40f, $"{_fold:0} degrees at least");
        Check($"{what}: arms stay clear of the legs", _arms > 0.07f, $"{_arms * 100:0} cm apart at least, {_pair}");
        (_n, _hands, _legs, _fold, _arms) = (0, 0f, 0f, 180f, 1f);
    }

    private void Look()
    {
        bool down = Motor.IsLowering;
        if (!(Motor.IsLedgeClimbing || down)) return;
        _n++;
        Vector3 edge = Motor.LedgePoint, n = Motor.LedgeNormal;
        float t = down ? 1f - Motor.LedgeProgress : Motor.LedgeProgress;
        foreach (string s in new[] { "Left", "Right" })
        {
            Vector3 hand = At(s + "Hand") - edge;
            float off = new Vector2(hand.Dot(n) - 0.01f, hand.Y - 0.04f).Length();
            if (t < 0.46f && off > _hands) _hands = off;
            foreach (string b in new[] { "Leg", "Foot", "ToeBase" })
            {
                Vector3 at = At(s + b) - edge;
                float inside = Mathf.Min(-at.Dot(n), -at.Y);
                if (inside > _legs) (_legs, _which) = (inside, $"{s}{b} at {t:0.00}");
            }
            _fold = Mathf.Min(_fold, Mathf.RadToDeg((At(s + "Leg") - At(s + "UpLeg")).AngleTo(At("Neck") - At("Hips"))));
            // On top, the hands may rest on the knees as she stands
            if (t < 0.7f) foreach (string o in new[] { "Left", "Right" })
            {
                Vector3[] near = Geometry3D.GetClosestPointsBetweenSegments(At(s + "ForeArm"), At(s + "Hand"), At(o + "Leg"), At(o + "Foot"));
                float gap = near[0].DistanceTo(near[1]);
                if (gap < _arms) (_arms, _pair) = (gap, $"{s} arm, {o} shin at {t:0.00}");
            }
        }
    }
}
