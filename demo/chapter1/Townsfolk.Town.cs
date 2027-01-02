using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

// The same people with something to do and somewhere to go. TownLife tells them what; how they walk, sit, make room and run is here.
public partial class Townsfolk
{
    public bool Town { get; init; }                                                         // led by TownLife instead of To
    public Func<IEnumerable<(Vector3 At, Vector3 Going, float Wide)>> MakesRoomFor { get; init; }   // global: people and animals on the move

    public Func<Vector3, float> Floor { get; init; }                                        // global: how high the ground is where they walk. Null: level

    public const float SideStep = 1.3f, SideSpeed = 2.6f, Foresees = 1.3f;                  // metres, m/s, seconds
    public string Does { get; private set; } = "stand";
    public bool Walking => _way.Count > 0;
    public bool Parked => !Visible;
    public Vector3 Place { get; private set; }                                              // global, before any step aside
    public Vector3 Aside { get; private set; }

    private readonly Queue<Vector3> _way = new();
    private Vector3 _facing;            // global, a direction
    private float _seat, _sidePick, _runPace;
    private bool _runs, _stepping;
    private static readonly Dictionary<string, Animation> _clips = new();

    private void ReadyForTown(Skeleton3D skeleton)
    {
        var library = _anim.GetAnimationLibrary("");
        string path = _anim.GetNode(_anim.RootNode).GetPathTo(skeleton);
        foreach (string clip in new[] { "sit_bench", "chat", "browse", "drive_wagon", "ride_motorcycle" })
            if (!library.HasAnimation(clip)) library.AddAnimation(clip, _clips.TryGetValue(clip, out var made) ? made : _clips[clip] = PoseClips.AboutTown(clip, skeleton, path));
        _anim.GetAnimation("jog").LoopMode = Animation.LoopModeEnum.Linear;
        _runPace = PoseClips.GaitSpeed(_anim, skeleton, "jog") * skeleton.GetParent<Node3D>().GlobalBasis.Scale.X;
        Place = GlobalPosition;
    }

    // Put straight there. Only while nobody looks
    public void Into(Vector3 at, Vector3 facing, string does, float seat)
    {
        _way.Clear();
        (Place, Aside, _facing, Does, _seat, _runs, _stepping) = (at, Vector3.Zero, facing, does, seat, false, false);
        GlobalPosition = at;
        Rotation = new(0f, Heading(facing), 0f);
        (Visible, ProcessMode) = (true, ProcessModeEnum.Inherit);
    }

    public void Go(IEnumerable<Vector3> way, Vector3 facing, string does, float seat, bool runs = false)
    {
        _way.Clear();
        foreach (var at in way) _way.Enqueue(at);
        (_facing, Does, _seat, _runs) = (facing, does, seat, runs);
    }

    public void Park()
    {
        _way.Clear();
        (Visible, ProcessMode) = (false, ProcessModeEnum.Disabled);      // its body goes with it
        GlobalPosition = Place = Place with { Y = Place.Y - 50f };
    }

    // On a seat that goes somewhere, in the pose for it, or off it again with null. How far through the pose is up to whoever drives: at
    public void Seated(Node3D seat, string pose = null, Func<float> at = null)
    {
        (_on, _pose, _poseAt) = (seat, pose, at);
        _way.Clear();
        // Nor may they look for the vehicle themselves: they sit inside it, and Jolt holds it back for that
        if (_body != null) (_body.CollisionLayer, _body.CollisionMask) = seat == null ? (ParkourClasses.Combatant.FighterLayer, 1u) : (0u, 0u);
        if (seat != null) { Visible = true; ProcessMode = ProcessModeEnum.Inherit; }
        else { _anim.Play("idle", 0.2f); _anim.SpeedScale = 1f; }
    }
    private Node3D _on;
    private string _pose;
    private Func<float> _poseAt;

    private static float Heading(Vector3 way) => Mathf.Atan2(-way.X, -way.Z);

    private void LiveInTown(float dt)
    {
        if (_on != null)
        {
            Basis turned = _on.GlobalBasis.Orthonormalized();
            GlobalTransform = new(turned, _on.GlobalPosition - turned.Y * 0.87f * Size);
            Place = GlobalPosition;
            if (_anim.CurrentAnimation != _pose) _anim.Play(_pose, 0f, 0f);
            _anim.Seek(Mathf.Clamp(_poseAt?.Invoke() ?? 0.5f, 0f, 0.999f) * _anim.CurrentAnimationLength, true);
            return;
        }
        Vector3 facing = _facing, lane = Vector3.Zero;
        bool moves = false;
        if (_way.TryPeek(out var next))
        {
            Vector3 way = (next - Place) with { Y = 0f };
            float pace = _runs ? _runPace : _pace;
            if (way.Length() <= pace * dt + 0.02f) { Place = next; _way.Dequeue(); }
            else
            {
                facing = way.Normalized();
                // Everyone keeps to the right, so that two can pass
                if (_way.Count > 1 || way.Length() > 1.5f) lane = facing.Cross(Vector3.Up) * 0.45f;
                Place += facing * pace * dt;
                if (Floor != null) Place = Place with { Y = Floor(Place) };
                moves = true;
            }
        }
        bool sits = !Walking && Does == "sit";
        Aside = Aside.MoveToward(sits ? Vector3.Zero : MakeRoom() ?? lane, SideSpeed * dt);
        Vector3 at = Place + Aside;
        if (Floor != null && !sits && Aside.LengthSquared() > 0.01f) at.Y += Floor(at) - Floor(Place);
        at += (sits ? Vector3.Down * (0.87f * Size - _seat) : Vector3.Zero);
        float side = ((at - GlobalPosition) with { Y = 0f }).Length() / dt;
        GlobalPosition = sits || at.Y > GlobalPosition.Y ? GlobalPosition.Lerp(at, 1f - Mathf.Exp(-12f * dt)) with { X = at.X, Z = at.Z } : at;
        Rotation = new(0f, Mathf.LerpAngle(Rotation.Y, Heading(facing), 1f - Mathf.Exp(-7f * dt)), 0f);
        string clip = moves ? _runs ? "jog" : "walk" : side > 0.4f ? "walk" : Does switch { "sit" => "sit_bench", "talk" => "chat", "browse" => "browse", _ => "idle" };
        if (_anim.CurrentAnimation != clip) _anim.Play(clip, 0.25f, clip is "chat" or "browse" ? 0.22f : 1f);
    }

    // Where whoever comes would be in a moment: out of that line, to the side one is on already. Null when nobody comes
    private Vector3? MakeRoom()
    {
        if (MakesRoomFor != null) foreach (var (from, going, wide) in MakesRoomFor())
        {
            Vector3 off = (Place - from) with { Y = 0f }, flat = going with { Y = 0f };
            float speed = flat.Length();
            if (speed < 0.6f || off.Length() > speed * Foresees + wide + 1f) continue;
            Vector3 dir = flat / speed, right = dir.Cross(Vector3.Up);
            float ahead = off.Dot(dir), side = off.Dot(right);
            if (ahead < -0.6f || Mathf.Abs(side) > wide + 0.35f) continue;
            if (!_stepping)
            {
                _sidePick = side >= 0f ? 1f : -1f;
                if (!Free(right * _sidePick) && Free(-right * _sidePick)) _sidePick = -_sidePick;
            }
            _stepping = true;
            return right * (_sidePick * (wide + SideStep - 0.35f) - side);
        }
        _stepping = false;
        return null;
    }

    private bool Free(Vector3 way)
    {
        using var ask = PhysicsRayQueryParameters3D.Create(Place + Vector3.Up * 0.9f + way * 0.4f, Place + Vector3.Up * 0.9f + way * (SideStep + 0.6f), 1);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(ask);
        return hit.Count == 0;
    }
}
