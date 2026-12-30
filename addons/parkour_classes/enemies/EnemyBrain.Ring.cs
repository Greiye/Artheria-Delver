using Godot;

namespace ParkourClasses;

// Where it should stand round its foe: which way from them, and how far
public sealed record EnemyPost(string Role, Vector3 Way, float Far)
{
    public const float Usual = 3f, Furthest = 3.5f;
}

// Taking up a place round the foe while others have their turn. The squad hands the places out, AgentAi.Ring says which.
public sealed partial class EnemyBrain
{
    public EnemyPost Post { get; internal set; }
    internal bool KeepsOff => _book.KeepsAway || IsBard;
    private bool IsBard => _host.Kit?.As<BardKit>() != null;

    private const float Settled = 14f, Hurry = 50f, Patient = 4f;       // degrees off its place that will do, and from which it runs; seconds before it attacks from where it is
    private float _flank;
    private int _pace = 1;

    // From the foe: how far round it still has to go, in degrees, positive to the left
    private float Off => Post == null ? 0f : Mathf.RadToDeg((-ToFoe).SignedAngleTo(Post.Way, Vector3.Up));

    // On its way to their back. It doesn't attack from the front in the meantime, unless there is no getting there
    public bool GoingRound => Post is { Role: "back" } && Mathf.Abs(Off) > Hurry && _flank < Patient;

    private void TakePost(float dt)
    {
        float off = Off, far = ToFoe.Length(), stand = HasTurn && !GoingRound ? Mathf.Min(_book.Stand + 0.3f, Post.Far) : Post.Far;
        bool back = Post.Role == "back", going = Mathf.Abs(off) > Hurry;
        _flank = back && going ? _flank + dt : Mathf.Max(0f, _flank - dt * 0.5f);
        Doing = back ? going ? "getting behind" : "behind" : Post.Role == "front" ? "holding the front" : "circling";
        Face = ToFoe;
        Vector3 to = ToFoe.Normalized(), left = to.Rotated(Vector3.Up, Mathf.Pi * 0.5f) * -1f;     // round them with the angle growing
        if (far > EnemyPost.Furthest + 3f && !back) { (Wish, Run) = (to, far > EnemyPost.Furthest + 4f); return; }
        // A step or two to either side of its place, so nobody just stands there
        if (Mathf.Abs(off) > Settled) _pace = off > 0f ? 1 : -1;
        float room = back && going ? stand + 0.7f : stand, gap = far - room;
        Vector3 wish = left * _pace * (Mathf.Abs(off) > Settled ? 1f : 0.45f) + to * Mathf.Clamp(gap * 0.9f, -1f, 1f);
        Wish = wish.LimitLength(back && going ? 1f : 0.8f);
        Run = back && going && far > 1.8f;
        BoxGuard(dt, far);
    }

    // With a drop this close there is no jumping aside
    private bool NearDrop => Edges.Near(Self, 2.8f);
}

// Floor to stand on, and where it ends
public static class Edges
{
    private const float Deep = 1.6f;        // metres down that is too far to step off
    public const float Climb = 1.35f;       // metres up that it can still get onto: a hop, and the hands

    public static bool Floor(Combatant who, Vector3 at) => Area.Ray(who, at + Vector3.Up * Climb, at + Vector3.Down * Deep, out _, out _, out _);

    public static bool Near(Combatant who, float far)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector3 way = Vector3.Forward.Rotated(Vector3.Up, i * Mathf.Pi / 4f), chest = who.Body.GlobalPosition + Vector3.Up * 0.8f;
            if (Area.Ray(who, chest, chest + way * far, out _, out _, out _)) continue;       // something to stop it
            for (float s = 0.7f; s <= far; s += 0.7f) if (!Floor(who, who.Body.GlobalPosition + way * s)) return true;
        }
        return false;
    }

    // Floor all the way to someone, and a step past them
    public static bool Between(Combatant who, Combatant foe)
    {
        Vector3 from = who.Body.GlobalPosition, to = foe.Body.GlobalPosition - from;
        if (Mathf.Abs(to.Y) > 1.2f) return false;
        float far = (to with { Y = 0f }).Length();
        Vector3 way = (to with { Y = 0f }).Normalized();
        for (float s = 0.7f; s < far + 1f; s += 0.7f) if (!Floor(who, from + way * s)) return false;
        return true;
    }

    // Its own feet don't take it over an edge: what is left of this speed when the part that would is taken out
    public static Vector3 Keep(Combatant who, Vector3 own)
    {
        Vector3 flat = own with { Y = 0f };
        float speed = flat.Length();
        if (speed < 0.05f) return own;
        Vector3 way = flat / speed;
        Vector3 at = who.Body.GlobalPosition;
        bool Safe(Vector3 w) => Floor(who, at + w * (0.4f + speed * 0.08f));
        // To either side as well, or going along an edge brings it closer and closer
        bool Clear(Vector3 w) => Safe(w) && Floor(who, at + w.Rotated(Vector3.Up, 0.9f) * 0.35f) && Floor(who, at + w.Rotated(Vector3.Up, -0.9f) * 0.35f);
        if (Clear(way)) return own;
        foreach (float turn in new[] { 25f, -25f, 45f, -45f, 80f, -80f })
        {
            Vector3 along = way.Rotated(Vector3.Up, Mathf.DegToRad(turn));
            if (Clear(along)) return along * speed * Mathf.Cos(Mathf.DegToRad(turn)) + Vector3.Up * own.Y;
        }
        // Somewhere narrow: the middle of the way has to do
        if (Safe(way)) return own;
        return Vector3.Up * own.Y;
    }
}
