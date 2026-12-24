using System;
using Godot;
using ParkourMovement;

namespace ParkourWeapons;

// Weapons that take both hands: how they are held, swung and carried on the back. Their moves and poses come with them, see LongWeapon.
public partial class ParkourWeapons
{
    public event Action<LongMove> SwungLong;

    private const int LongSwing = 5;                    // _swing, for these
    private const float WindUp = 0.28f, Through = 0.64f;    // shares of a swing: drawn back, and past the target
    private const float Tilt = 0.55f;                   // radians up or down that a blow follows the aim

    public LongWeapon Long => Item?.Made?.Long;
    public LongMove Move => _swing == LongSwing ? _move : null;     // the one being made
    public bool OnBack { get; private set; }            // put away behind, since the hands or the back are needed
    private bool TakesBoth => Long != null || Current == Weapon.Bow;

    private MeshInstance3D _onBack, _arrow;
    private BoneAttachment3D _spine;
    private Vector3 _between;       // from the bone to between the shoulder blades, in the skeleton's rest pose, metres
    private float _behind, _handsBack, _holding;     // 0 in the hands, 1 on the back
    private LongMove _move;
    private Transform3D _held = Transform3D.Identity, _start;
    private Vector2 _hands;
    private Vector3 _along;
    private float _swungAt;
    private bool _again;

    private void AttachLong(Func<string, int> bone)
    {
        int spine = bone("Spine2");
        Skeleton.AddChild(_spine = new BoneAttachment3D { BoneName = Skeleton.GetBoneName(spine) });
        _spine.AddChild(_onBack = new MeshInstance3D { Name = "OnBack", Visible = false, TopLevel = true });
        _made.AddChild(_arrow = new MeshInstance3D { Name = "Nocked", Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _backRest = Skeleton.GetBoneGlobalRest(spine);
    }
    private Transform3D _backRest;

    // Every physics frame: on the back for climbing, hanging, vaults, rolls and flips, lying down or limp
    private void CarryLong(float dt)
    {
        bool free = Motor.FreeToAct || Motor.IsDashing || Motor.IsSteppingUp;
        _handsBack = free ? _handsBack + dt : 0f;
        OnBack = TakesBoth && (!free || (OnBack && _handsBack < 0.12f));
        if (OnBack && _swing == LongSwing) _swing = 0;
        if (OnBack) _again = false;
    }

    // Aiming thrusts, or without a point swings the hardest. Crouched it goes for the legs. Otherwise one move after another
    private void SwingLong()
    {
        _again = false;
        if (Long == null || OnBack || !CanUse) return;
        if (_swing > 0) { _again = _swingTime > _swingLength * 0.4f; return; }
        var moves = Long.Moves;
        int pick = Motor.IsCrouching ? Array.FindIndex(moves, m => m.Low) : -1;
        if (pick < 0 && InputMap.HasAction(AimAction) && Input.IsActionPressed(AimAction))
        {
            pick = Array.FindIndex(moves, m => m.Point);
            for (int i = 0; i < moves.Length && Array.FindIndex(moves, m => m.Point) < 0; i++) if (pick < 0 || moves[i].Damage > moves[pick].Damage) pick = i;
        }
        if (pick < 0) pick = _combo++ % moves.Length;
        _comboTimer = 1.6f;
        _move = moves[pick];
        _start = _held;
        BeginSwing(LongSwing, 0.6f * _move.Time);
        _swungAt = 0f;
        Sounds?.Play("hammer_swing", Shoulder, 0f, _move.Damage > 1.05f ? 0.95f : 1.15f);
        SwungLong?.Invoke(_move);
    }

    // The body's own space, where the poses are: level, below the middle of the shoulders, so it dips and leans with them
    private Transform3D Stance(bool swinging)
    {
        Vector3 middle = (Shoulder + Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_leftArm).Origin) * 0.5f, front = Skeleton.GlobalBasis.Z with { Y = 0f };
        if (swinging || front.LengthSquared() < 0.01f) front = -Motor.Body.GlobalBasis.Z with { Y = 0f };
        front = front.Normalized();
        var turn = new Basis(front.Cross(Vector3.Up), Vector3.Up, -front);
        return new Transform3D(turn, middle - turn * new Vector3(0f, 1.42f, 0.03f));
    }

    // Tilted to where the aim is, about the chest
    private Transform3D Tilted(Transform3D stance, Transform3D pose, float share)
    {
        if (_move.Low)
        {
            // Crouched, the whole of it comes up by what would be in the ground
            var low = stance * pose;
            low.Origin.Y += share * Mathf.Max(0f, Motor.Body.GlobalPosition.Y + 0.12f - (low.Origin.Y - low.Basis.Z.Y * Long.Tip));
            return low;
        }
        if (share <= 0f) return stance * pose;
        Vector3 chest = stance * new Vector3(0f, 1.25f, 0f), to = AimPoint - chest;
        float up = Mathf.Clamp(Mathf.Atan2(to.Y, new Vector2(to.X, to.Z).Length()), -Tilt, Tilt) * share;
        var about = new Transform3D(Basis.Identity, new Vector3(0f, 1.25f, 0f)) * new Transform3D(new Basis(Vector3.Right, up), Vector3.Zero) * new Transform3D(Basis.Identity, new Vector3(0f, -1.25f, 0f));
        return stance * about * pose;
    }

    // Where it is this far through a swing: drawn back from wherever it was, through the target, and home
    private Transform3D PoseAt(float t) => t < WindUp ? _start.InterpolateWith(_move.Path(0f), Mathf.SmoothStep(0f, 1f, t / WindUp))
        : t < Through ? _move.Path((t - WindUp) / (Through - WindUp)) : _move.Path(1f).InterpolateWith(Long.Ready, Mathf.SmoothStep(0f, 1f, (t - Through) / (1f - Through)));

    private static float Striking(float t) => Mathf.SmoothStep(0f, WindUp, t) * (1f - Mathf.SmoothStep(Through, 1f, t));

    // Whatever is between the chest and the ends of it as it goes round
    private void StrikeLong(float t, float dt)
    {
        float from = Mathf.Max(_swungAt, WindUp), to = Mathf.Min(t, Through);
        _swungAt = t;
        if (to <= from) return;
        var stance = Stance(true);
        const int steps = 3;
        for (int i = 1; i <= steps; i++)
        {
            float at = Mathf.Lerp(from, to, i / (float)steps);
            var pose = Tilted(stance, PoseAt(at), 1f);
            _along = -pose.Basis.Z - -Tilted(stance, PoseAt(at - 0.02f), 1f).Basis.Z;
            Touch(stance, pose.Origin - pose.Basis.Z * (Long.Tip + 0.08f));
            if (_move.BothEnds) Touch(stance, pose.Origin + pose.Basis.Z * (Long.Butt + 0.08f));
        }
    }

    private void Touch(Transform3D stance, Vector3 end)
    {
        Vector3 chest = stance * new Vector3(0f, 1.25f, 0f), ahead = -stance.Basis.Z;
        if (_move.Low) chest.Y = Mathf.Max(end.Y, Motor.Body.GlobalPosition.Y + 0.25f);
        if ((end - chest).Dot(ahead) < 0.15f) return;       // behind, on its way round
        if (_move.Low) end.Y = chest.Y;
        if (!Cast(chest, end, out Vector3 point, out Vector3 normal, out GodotObject what) || !_struck.Add(what)) return;
        if (Strike(what, Item.Made.Swing * _move.Damage * Power, point, (end - chest).Normalized())) Teach(true);
        Item.Made.Struck?.Invoke(what);
        Mark(point, normal, what is CharacterBody3D);
        if (_move.Cuts && Sounds != null) Sounds.Meet(Weapon.Knife, what, point, SlashDamage); else Thunk(point, what, HammerDamage);
    }

    // Every frame, instead of the one-handed poses
    private void HoldInBoth(float dt, MadeWeapon made)
    {
        bool shown = Current != Weapon.None && CanUse, bow = made.Bow != null;
        var hand = (Node3D)_made.GetParent();
        _made.Mesh = _onBack.Mesh = bow ? made.Bow.Shape(OnBack ? 0f : Drawn) : made.Mesh;
        _behind = Mathf.MoveToward(_behind, OnBack ? 1f : 0f, dt * 5.5f);
        _made.Visible = shown && _behind <= 0f;
        _onBack.Visible = !_made.Visible && (shown || Motor.IsFallen);
        if (_onBack.Visible)
        {
            var there = Behind(bow);
            _onBack.GlobalTransform = (hand.GlobalTransform * _knifeGrip).Orthonormalized().InterpolateWith(there, Mathf.SmoothStep(0f, 1f, _behind));
        }
        _kick = Mathf.MoveToward(_kick, 0f, dt * 7f);
        bool free = shown && !OnBack && !Motor.IsRagdolling;
        _holding = Mathf.MoveToward(_holding, free ? 1f : 0f, dt * (free ? 6f : 14f));
        _raise = Mathf.MoveToward(_raise, bow && free && (_drawing || Drawn > 0f || _hot > 0f || IsAiming) ? 1f : 0f, dt * 7f);
        Hands.RightHandBusy = free && (!bow || _raise > 0f);
        Motor.OneHanded = false;
        if (Motor.Ragdoll != null) Motor.Ragdoll.AimAt = null;
        if (!free || _holding <= 0f) { _arrow.Visible = false; if (!bow) _held = Long.Ready; return; }
        if (bow) { HoldBow(made.Bow); return; }

        float t = _swing == LongSwing ? _swingTime / _swingLength : 0f, strike = _swing == LongSwing ? Striking(t) : 0f;
        _held = _swing == LongSwing ? PoseAt(t) : _held.InterpolateWith(Long.Ready, 1f - Mathf.Exp(-10f * dt)).Orthonormalized();
        Vector2 hands = _swing == LongSwing ? Long.Hands.Lerp(_move.Hands ?? Long.Hands, strike) : Long.Hands;
        var stance = Stance(false).InterpolateWith(Stance(true), _swing == LongSwing ? Mathf.SmoothStep(0f, WindUp, t) : 0f);
        Grip(_swing == LongSwing ? Tilted(stance, _held, strike) : stance * _held, stance.Basis.X, hands, _swing == LongSwing && _move.Spins ? 1f - strike : 1f);
    }

    private void Grip(Transform3D weapon, Vector3 side, Vector2 hands, float wrists)
    {
        float weight = Mathf.SmoothStep(0f, 1f, _holding);
        Vector3 way = -weapon.Basis.Z, right = Shoulder, left = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_leftArm).Origin;
        var at = weapon with { Origin = weapon.Origin + way * hands.X };
        var turn = TwoHands.Hand(at, right, 0.45f * wrists);
        Vector3 aim = -turn.Z;
        Ik.Right = new HandIK.Hand { Target = at.Origin - aim * 0.09f, Weight = weight, Aim = aim, Up = turn.Y, AimWeight = weight, Reach = 0.17f, Joint = Vector3.Down + side * 0.7f };
        // The weapon goes with that hand
        var inHand = new Basis(Quaternion.Identity.Slerp((turn.Transposed() * weapon.Basis).Orthonormalized().GetRotationQuaternion(), weight));
        _made.Transform = _knifeGrip * new Transform3D(inHand, inHand * new Vector3(0f, 0f, hands.X * weight));

        // The other slides along it to where it can reach
        float place = hands.Y, near = hands.X + Mathf.Sign(hands.Y - hands.X) * 0.1f, reach = _arm + 0.07f;
        for (int i = 1; i <= 6 && (weapon.Origin + way * place).DistanceTo(left) > reach; i++) place = Mathf.Lerp(hands.Y, near, i / 6f);
        var other = weapon with { Origin = weapon.Origin + way * place };
        var palm = TwoHands.Hand(other, left, 0.45f * wrists);
        float holds = weight * (1f - Mathf.SmoothStep(reach + 0.05f, reach + 0.2f, other.Origin.DistanceTo(left)));
        Ik.Left = new HandIK.Hand { Target = other.Origin + palm.Z * 0.09f, Weight = holds, Aim = -palm.Z, Up = palm.Y, AimWeight = holds, Reach = 0.1f, Joint = Vector3.Down - side * 0.7f };
    }

    // Flat against the back, the far end over the right shoulder. The skeleton faces +Z, so its right is -X
    private Transform3D Behind(bool bow)
    {
        Vector3 up = new Vector3(-0.5f, 0.87f, 0f).Normalized();
        var lie = bow ? new Basis(Vector3.Forward, up, Vector3.Forward.Cross(up)) : new Basis(up.Cross(Vector3.Back) * -1f, Vector3.Forward, -up);
        if (lie.Determinant() < 0f) lie.X = -lie.X;
        float middle = bow ? 0f : (Long.Tip - Long.Butt) * 0.5f, scale = Skeleton.GlobalBasis.Scale.X;
        var bone = _spine.GlobalTransform.Orthonormalized();
        var rest = _backRest.Orthonormalized();
        Vector3 on = Vector3.Forward * (bow ? 0.13f : 0.16f) + Vector3.Up * 0.02f - up * middle;
        return new Transform3D(bone.Basis * rest.Basis.Inverse() * lie, bone.Origin + bone.Basis * rest.Basis.Inverse() * on);
    }
}
