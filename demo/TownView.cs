using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;

// What the town layout shows: the close look (a name, and what X would do) and the senses, which mark people to talk to, things to use and
// edges to climb, through walls too. Both are looked up a few times a second and only drawn in between.
public partial class TownView : Control
{
    public enum Kind { Person, Thing, Handhold }
    public readonly record struct Mark(Kind Kind, Vector3 At, Vector3 To, string Text);     // To: the other end of an edge

    public const float LookRange = 14f, SenseRange = 30f, HoldRange = 14f, Named = 15f;     // metres
    private const float LookEvery = 0.1f, SenseEvery = 0.3f, LookCone = 0.16f;              // seconds, and radians off the middle
    private const int Ways = 24;
    private static readonly Color Talks = new(1f, 0.8f, 0.35f), Uses = new(0.45f, 0.8f, 1f), Climbs = new(0.55f, 1f, 0.6f);

    public DemoPlayer Player { get; init; }
    public List<Mark> Marks { get; } = new();
    public string LookText { get; private set; } = "";
    public Node3D LookedAt { get; private set; }
    public bool Sensing { get; private set; }

    private Vector3 _lookAt;
    private float _lookIn, _senseIn, _shown;
    private FloatItem _label;
    private readonly List<Rect2> _names = new();
    private readonly PhysicsRayQueryParameters3D _ray = new() { CollisionMask = 1 };

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        _ray.Exclude = [Player.GetRid()];
        _label = FloatingLabels.Register(() => _lookAt, () => LookText, () => FloatPriority.Prompt, new Color(1f, 0.92f, 0.55f));
    }

    public override void _ExitTree() => FloatingLabels.Unregister(_label);

    public void Tick(float dt, bool looks, bool senses)
    {
        if (!looks) { if (LookedAt != null || LookText != "") (LookedAt, LookText) = (null, ""); _lookIn = 0f; }
        else if ((_lookIn -= dt) <= 0f) { _lookIn = LookEvery; Look(); }

        if (senses && (_senseIn -= dt) <= 0f) { _senseIn = SenseEvery; Sense(); }
        if (!senses) _senseIn = 0f;
        Sensing = senses;
        float shown = Mathf.MoveToward(_shown, senses ? 1f : 0f, dt * 5f);
        if (shown == 0f && _shown == 0f) return;
        _shown = shown;
        Visible = shown > 0f && Player.Ui.Effective != UiMode.Hidden;
        if (shown == 0f) Marks.Clear();
        QueueRedraw();
    }

    // ---------- the close look ----------
    private void Look()
    {
        Vector3 eye = Player.Camera.Camera.GlobalPosition, ahead = -Player.Camera.Camera.GlobalBasis.Z;
        (Node3D best, Vector3 at, float off) = (null, default, LookCone);
        void Weigh(Node3D it, Vector3 where)
        {
            Vector3 to = where - eye;
            float side = ahead.AngleTo(to);
            if (side >= off || where.DistanceTo(Player.GlobalPosition) > LookRange || !Seen(eye, where)) return;
            (best, at, off) = (it, where, side);
        }
        foreach (var it in Interactable.All) if (it.Live && it.GetParent() is not Townsfolk) Weigh(it, it.Anchor);
        foreach (var prop in Prop.All) if (prop is { CanLift: true, Visible: true }) Weigh(prop, prop.GlobalPosition);
        foreach (var body in Townsfolk.All) if (!body.Parked) Weigh(body, body.GlobalPosition + Vector3.Up * 1.45f * body.Size);
        LookedAt = best;
        if (best == null) { LookText = ""; return; }
        _lookAt = at + Vector3.Up * 0.3f;
        LookText = Words(best);
    }

    private string Words(Node3D it)
    {
        var use = it as Interactable ?? (it as Townsfolk)?.Talk;
        string name = it switch { Interactable i => i.Called, Townsfolk who => who.Called, Prop prop => Capital(prop.Kind.Name), _ => "" };
        string does = use is { Live: true } ? use.Prompt() : it is Prop p ? $"Pick up {p.Kind.Name}" : null;
        if (does == null) return it is Townsfolk ? $"{name}\nNothing to say" : name;
        bool now = use != null ? Player.InReach == use : Player.PropInReach == it;
        does = now ? $"[{MoveList.ButtonFor(DemoPlayer.InteractAction, Player.OnPad)}] {does}" : $"{does} (come closer)";
        return string.IsNullOrEmpty(name) ? does : $"{name}\n{does}";
    }

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];

    // Nothing in the way, apart from what is being looked at
    private bool Seen(Vector3 eye, Vector3 at) => !Cast(eye, at, out Vector3 hit, out _) || hit.DistanceTo(at) < 0.7f;

    private bool Cast(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal)
    {
        (_ray.From, _ray.To) = (from, to);
        using var hit = Player.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        bool any = hit.Count > 0;
        (at, normal) = any ? (hit[RayHit.Position].AsVector3(), hit[RayHit.Normal].AsVector3()) : (to, Vector3.Zero);
        return any;
    }

    // ---------- the senses ----------
    private void Sense()
    {
        Marks.Clear();
        Vector3 me = Player.GlobalPosition;
        foreach (var it in Interactable.All)
        {
            if (!it.Live || it.Anchor.DistanceTo(me) is var far && far > SenseRange) continue;
            bool person = it.GetParent() is Townsfolk;
            string text = far > Named ? "" : string.IsNullOrEmpty(it.CalledOrParent) ? it.Prompt() : it.CalledOrParent;
            Marks.Add(new(person ? Kind.Person : Kind.Thing, it.Anchor + (person ? Vector3.Up * 0.6f : Vector3.Zero), default, text));
        }
        foreach (var prop in Prop.All)
            if (prop is { CanLift: true, Visible: true } && prop.GlobalPosition.DistanceTo(me) < SenseRange * 0.5f) Marks.Add(new(Kind.Thing, prop.GlobalPosition, default, ""));
        Edges(me);
    }

    // Tops of walls all round that a jump brings within reach, and the holds of a climbing wall
    private void Edges(Vector3 feet)
    {
        var motor = Player.Motor;
        bool mantle = motor.Row.Has(Maneuver.Mantle), grab = motor.Row.Has(Maneuver.LedgeGrab);
        const float jump = 1.15f, low = 0.9f;       // as ParkourMotor.LedgeAhead has it
        float most = jump + Mathf.Max(mantle ? motor.Row.MantleMaxHeight : 0f, grab ? motor.HangReach : 0f);
        if (mantle || grab)
            for (int i = 0; i < Ways; i++)
            {
                Vector3 way = Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Tau / Ways), from = feet + Vector3.Up * low;
                if (!Cast(from, from + way * HoldRange, out Vector3 wall, out Vector3 normal) || Mathf.Abs(normal.Y) > 0.3f) continue;
                Vector3 over = wall - normal * 0.15f;
                if (!Cast(over with { Y = feet.Y + most }, over with { Y = feet.Y + low }, out Vector3 top, out Vector3 up) || up.Y < 0.7f) continue;
                if (Cast(top + Vector3.Up * 0.05f, top + Vector3.Up * 1.2f, out _, out _)) continue;       // no room on it
                Vector3 middle = wall with { Y = top.Y }, along = normal.Cross(Vector3.Up).Normalized() * 0.45f;
                Marks.Add(new(Kind.Handhold, middle - along, middle + along, ""));
            }
        if (!motor.LimbClimbing) return;
        foreach (var node in GetTree().GetNodesInGroup(motor.HoldGroup))
            if (node is Node3D hold && hold.GlobalPosition.DistanceTo(feet) < HoldRange) Marks.Add(new(Kind.Handhold, hold.GlobalPosition, hold.GlobalPosition, ""));
    }

    public override void _Draw()
    {
        if (GetViewport()?.GetCamera3D() is not { } camera) return;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.03f, 0.05f, 0.09f, 0.34f * _shown));
        var font = ThemeDB.FallbackFont;
        _names.Clear();
        foreach (var mark in Marks)
        {
            if (camera.IsPositionBehind(mark.At)) continue;
            Vector2 at = camera.UnprojectPosition(mark.At);
            float far = camera.GlobalPosition.DistanceTo(mark.At), wide = Mathf.Clamp(130f / Mathf.Max(far, 1f), 8f, 18f);
            var color = (mark.Kind == Kind.Person ? Talks : mark.Kind == Kind.Thing ? Uses : Climbs) with { A = _shown * Mathf.Clamp(1.2f - far / 40f, 0.45f, 1f) };
            switch (mark.Kind)
            {
                case Kind.Handhold:
                    if (mark.At == mark.To) DrawCircle(at, wide * 0.5f, color);
                    else if (!camera.IsPositionBehind(mark.To)) DrawLine(at, camera.UnprojectPosition(mark.To), color, 5f, true);
                    break;
                case Kind.Person:
                    DrawCircle(at, wide, color with { A = color.A * 0.35f });
                    DrawArc(at, wide, 0f, Mathf.Tau, 24, color, 3.5f, true);
                    break;
                default:
                    Vector2 up = new(0f, wide), side = new(wide, 0f);
                    DrawPolyline([at - up, at + side, at + up, at - side, at - up], color, 3.5f, true);
                    break;
            }
            if (mark.Text == "") continue;
            // One name over another can't be read: the first of them stays
            float half = font.GetStringSize(mark.Text, HorizontalAlignment.Left, -1f, 16).X * 0.5f;
            var room = new Rect2(at.X - half, at.Y + wide, half * 2f, 22f);
            bool free = true;
            foreach (var other in _names) if (other.Intersects(room)) { free = false; break; }
            if (!free) continue;
            _names.Add(room);
            Vector2 under = at + new Vector2(-100f, wide + 19f);
            DrawStringOutline(font, under, mark.Text, HorizontalAlignment.Center, 200f, 16, 6, new Color(0f, 0f, 0f, color.A * 0.8f));
            DrawString(font, under, mark.Text, HorizontalAlignment.Center, 200f, 16, color);
        }
    }
}
