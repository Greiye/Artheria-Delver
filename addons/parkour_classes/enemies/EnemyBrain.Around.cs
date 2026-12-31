using System.Linq;
using Godot;

namespace ParkourClasses;

// What stands about, and what an enemy does with it: over it, behind it, in the way of it, or into someone's shins with it.
public sealed partial class EnemyBrain
{
    internal EnemySquad Squad => _squad;

    // --- Low walls, crates and platforms. A step is walked up, up to the waist is vaulted, higher is gone round

    public const float StepOver = 0.55f;                // metres. The body walks up this much by itself
    private const float Insist = 1.5f;                  // seconds it may go over something after getting nowhere round it
    private float _insist, _low, _against;

    public bool Crossing { get; private set; }          // over something low, so the body may vault it
    private bool _over;                                 // the way last looked at goes over something, until the next look

    // Between attacks it goes round things. On its way somewhere it goes over them
    private bool Bound => _insist > 0f || Doing is not ("circling" or "holding the front" or "behind" or "getting behind" or "keeping away" or "backing off" or "dodging" or "taking cover" or "making way")
        || (Fighting && Wish.Normalized().Dot(ToFoe.Normalized()) > 0.7f && ToFoe.Length() > EnemyPost.Furthest);

    // Whether something too high to step on is that way, and how far off. Stairs and ramps are not
    private bool Low(Vector3 way, out float far)
    {
        Vector3 feet = Here;
        far = 0f;
        _low = 9f;
        bool Meets(float height, out Vector3 at) => Area.Ray(Self, feet + Vector3.Up * height, feet + Vector3.Up * height + way * 1.3f, out at, out var normal, out var what) && normal.Y <= 0.7f && what is not CharacterBody3D;
        // A tabletop has nothing below it to go over by: round it
        if (!Meets(StepOver + 0.03f, out var face)) { far = -1f; return Meets(0.8f, out _); }
        far = _low = Flat(face - feet).Length();
        return !Ground(way * (far + 0.05f), out var top) || !Ground(way * Mathf.Max(0f, far - 0.12f), out var foot) || top.Y - foot.Y > StepOver;
    }

    // Somewhere to come down on the other side
    private bool Lands(Vector3 way, float far) => far >= 0f && new[] { far + 1.2f, far + 1.9f }.All(s => Edges.Floor(Self, Here + way * s) && !(Shuns != null && Ground(way * s, out var at) && Shuns(at)));

    // --- Noises

    internal bool Listens => Self.IsAlive && !Self.Routed && Foe == null && _squad.Leader == null && Tuning is { Noises: true, Chase: true } && Mind != null && GodotObject.IsInstanceValid(Self.Body) && Self.Body.IsInsideTree();

    internal void Hear(Vector3 at, float strength)
    {
        if (_home.DistanceTo(at) < Leash) Mind.Noise(this, at, strength);
    }

    // --- Cover, for those who fight from far off: out of sight between shots, and a step out to shoot

    private const float CoverReach = 4.5f, CoverStay = 1.2f, CoverPatience = 5f, CoverWait = 6f;
    private Vector3? _cover, _peek;
    private float _seek, _hidden, _noCover, _onWay;

    // Behind something of its own accord, it hasn't lost anyone
    private bool Hiding => _cover != null && _hidden < CoverPatience;

    private bool TakeCover(float dt)
    {
        _noCover -= dt;
        if (!Tuning.Cover || !_book.KeepsAway || _squad.Leader != null || !Tuning.Chase || _noCover > 0f || ToFoe.Length() < EnemyTuning.Nearby) { _cover = null; return false; }
        if ((_seek -= dt) <= 0f)
        {
            _seek = 0.4f;
            if (_cover is not { } old || !Shields(old)) { bool had = _cover != null; _cover = FindCover(); if (_cover == null) { _seek = had ? 0.4f : 1.5f; return false; } }
        }
        if (_cover is not { } spot) return false;
        Doing = "taking cover";
        Face = ToFoe;
        Vector3 to = Flat(spot - Here);
        _onWay = to.Length() > 0.25f ? _onWay + dt : 0f;
        if (_onWay > 2.5f) { (_cover, _noCover, _onWay) = (null, CoverWait, 0f); return false; }      // no getting there
        if (to.Length() > 0.25f) { (Wish, Run) = (to.Normalized() * Mathf.Clamp(to.Length() * 2f, 0.4f, 1f), to.Length() > 1.2f); _rest = Mathf.Max(_rest, 0.1f); }
        else if (_hidden < CoverStay) _rest = Mathf.Max(_rest, 0.1f);
        return true;
    }

    // Each look: how long it has been out of their sight
    private void CountHidden(bool seen, float dt)
    {
        if (seen || _cover == null) _hidden = 0f;
        else if ((_hidden += dt) >= CoverPatience) (_cover, _peek, _noCover, _hidden) = (null, null, CoverWait, 0f);     // they went elsewhere
    }

    private static readonly Vector3 Chest = Vector3.Up * 1.1f;
    private bool Shields(Vector3 spot) => Area.Ray(Self, spot + Chest, Foe.Body.GlobalPosition + Chest, out _, out _, out var what) && what is not CharacterBody3D
        && Area.Ray(Self, spot + Vector3.Up * 1.55f, Foe.Body.GlobalPosition + Vector3.Up * 1.55f, out _, out _, out what) && what is not CharacterBody3D;

    private Vector3? FindCover()
    {
        foreach (float far in new[] { 1.2f, 2.4f, 3.5f, CoverReach })
            for (int i = 0; i < 12; i++)
            {
                Vector3 way = Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Pi / 6f), spot = Here + way * far;
                float off = Flat(spot - Foe.Body.GlobalPosition).Length();
                if (off < EnemyTuning.Nearby + 0.5f || off > _book.Stand + 2f) continue;
                if (!Shields(spot) || !Edges.Floor(Self, spot) || (Shuns != null && Ground(way * far, out var at) && Shuns(at))) continue;
                if (Area.Ray(Self, Here + Vector3.Up * 0.6f, spot + Vector3.Up * 0.6f + way * 0.4f, out _, out _, out _)) continue;
                if (_squad.Brains.Exists(b => b != this && b._cover is { } taken && taken.DistanceTo(spot) < 1f)) continue;
                // No good if it can't shoot from beside it
                Vector3 side = Flat(Foe.Body.GlobalPosition - spot).Normalized().Rotated(Vector3.Up, Mathf.Pi * 0.5f);
                foreach (float step in new[] { 0.9f, -0.9f, 1.5f, -1.5f })
                {
                    Vector3 beside = spot + side * step;
                    if (Shields(beside) || !Edges.Floor(Self, beside) || Area.Ray(Self, spot + Chest, beside + Chest + side * Mathf.Sign(step) * 0.35f, out _, out _, out _)) continue;
                    _peek = beside;
                    return spot;
                }
            }
        return null;
    }

    // Out from behind it to where there is a shot
    private Vector3 StepOut() => _cover != null && _peek is { } at && Flat(at - Here) is var to && to.Length() is > 0.15f and < 3f ? to.Normalized() : Sideways();

    // --- Doorways. The last of them to come through one stays in it, and the way out is shut

    public Vector3? Door { get; internal set; }
    internal float DoorOff;             // seconds until it thinks of it again
    private const float DoorSearch = 6f, Narrowest = 0.7f, Widest = 2.2f, Room = 3.4f;

    internal bool MayHoldDoor => !KeepsOff && Foe != null && Able && DoorOff <= 0f && !_host.IsUnarmed;

    // Between it and the foe: a gap with walls at both sides, and more room before or behind
    internal bool FindDoor(out Vector3 at, out Vector3 through)
    {
        (at, through) = (default, ToFoe.Normalized());
        Vector3 to = through, left = to.Rotated(Vector3.Up, Mathf.Pi * 0.5f);
        float most = Mathf.Min(DoorSearch, ToFoe.Length() - 2f);
        for (float s = 0f; s <= most; s += 0.4f)
        {
            Vector3 here = Here + to * s;
            if (Width(here, left, out var middle) is not (> Narrowest and < Widest)) continue;
            if (Width(here + to * 1.3f, left, out _) < Room && Width(here - to * 1.3f, left, out _) < Room) continue;      // a passage
            if (!Edges.Floor(Self, middle)) continue;
            at = middle with { Y = Here.Y };
            return true;
        }
        return false;
    }

    private float Width(Vector3 at, Vector3 left, out Vector3 middle)
    {
        Vector3 chest = at + Chest;
        bool one = Area.Ray(Self, chest, chest + left * Room, out var a, out _, out var what) && what is not (CharacterBody3D or Prop), two = Area.Ray(Self, chest, chest - left * Room, out var b, out _, out what) && what is not (CharacterBody3D or Prop);
        middle = (a + b) * 0.5f - Chest;
        return one && two ? a.DistanceTo(b) : Room * 2f;
    }

    private bool HoldDoor()
    {
        if (Door is not { } spot || !Tuning.Cover) return false;
        Doing = "holding the doorway";
        Face = ToFoe;
        if (Flat(spot - Here) is var to && to.Length() > 0.2f) Wish = to.Normalized() * Mathf.Clamp(to.Length() * 2f, 0.3f, 1f);
        return true;
    }

    // --- Crates into their shins, and tables over

    private const float KickEvery = 7f, KickSearch = 3f;
    private float _kickAt;
    private Prop _boot;
    private const string Kicking = "kicking something over";
    private bool Kicks => Tuning.Furniture && _squad.Leader == null && (Kind is "Brawler" or "Shieldbearer" || Self.Weight >= 1.2f);

    // True while it is at it
    private bool KickSomething(float far)
    {
        if (!Kicks || _clock < _kickAt || far < 2f) return false;
        if (!Worth(_boot)) _boot = Prop.All.Where(Worth).MinBy(p => p.GlobalPosition.DistanceSquaredTo(Here));
        if (_boot == null) return false;
        Vector3 to = Flat(_boot.GlobalPosition - Here);
        Doing = Kicking;
        Face = to;
        if (to.Length() > _boot.Along(to.Normalized()) + Self.Radius + 0.55f) { Wish = to.Normalized(); return true; }
        if (!_host.CanAct || Self.Facing.AngleTo(to) > 0.4f) return true;
        _host.KickFurniture(_boot, true);
        _squad.Began(this);
        (_boot, _kickAt, _rest) = (null, _clock + KickEvery * (float)GD.RandRange(0.8, 1.4), Tuning.Rest);
        return true;
    }

    // Big, loose, and about on the way to them
    private bool Worth(Prop prop)
    {
        if (!GodotObject.IsInstanceValid(prop) || prop is not { IsBroken: false, Carrier: null, Kind.Solid: true, Freeze: false } || Mathf.Abs(prop.GlobalPosition.Y - prop.Extent.Y - Here.Y) > 0.3f) return false;
        Vector3 to = Flat(prop.GlobalPosition - Here), on = Flat(Foe.Body.GlobalPosition - prop.GlobalPosition);
        return to.Length() < KickSearch && on.Length() is > 1.2f and < 5.5f && to.AngleTo(on) < 0.6f;
    }
}
