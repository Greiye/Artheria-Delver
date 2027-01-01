using System;
using Godot;

// Films a conversation: close-ups of who speaks, over the shoulder when the player has to choose, and whatever is being talked about.
// It cuts, it never waits, and it holds still while somebody thinks. From Artheria-Python's talk_camera.gd.
public partial class TalkCamera : Camera3D
{
    public enum Shot { None, OverShoulder, CloseUp, Thing }
    public const float ReactionTime = 0.9f, QuickReaction = 0.5f, LeftOfFace = -0.22f;

    public Shot Now { get; private set; }
    public Godot.Collections.Array<Rid> Ignore { get; init; } = [];     // the bodies of those talking

    private Func<Vector3> _hero, _with;
    private float _side = 1f, _back;
    private bool _hands;
    private int _lines;

    public override void _Ready() => (Near, TopLevel) = (0.04f, true);

    // Called for every line: the faces of the player and of who speaks. answered: the player has just picked something.
    // hands: the speaker has gestures to show, so the shots of them go down to the waist
    public void Film(Func<Vector3> hero, Func<Vector3> speaker, bool choices, bool answered, bool hands = false)
    {
        _hands = hands;
        (_hero, _with, _back) = (hero, speaker, 0f);
        if (choices) Over(_hero(), _with(), 0.62f, LeftOfFace);        // the face leaves room for the answers beside it
        else if (answered) { Over(_with(), _hero(), -0.62f, 0f); _back = hands ? QuickReaction : ReactionTime; }
        else if (_lines == 0) Over(_hero(), _with(), 0.62f, 0f);
        else Close();
        _lines++;
    }

    // Something on the table, from the player's side of it
    public void FilmThing(Vector3 at, float size, bool choices)
    {
        _back = 0f;
        Now = Shot.Thing;
        Vector3 toward = Flat(_hero() - at), across = toward.Cross(Vector3.Up);
        Point(at + toward * 0.75f * size + across * 0.3f * size + Vector3.Up * 0.75f * size, at, 40f, choices ? LeftOfFace : 0f, false);
    }

    public override void _Process(double delta)
    {
        if (_back > 0f && (_back -= (float)delta) <= 0f) Close();
    }

    // The speaker's face, from the other side each time, and every second time far enough back to see the hands
    private void Close()
    {
        Now = Shot.CloseUp;
        _side = -_side;
        Vector3 face = _with(), toward = Flat(_hero() - face), across = toward.Cross(Vector3.Up) * _side;
        if (_hands) Point(face + toward * 1.85f + across * 0.5f + Vector3.Up * 0.02f, face - Vector3.Up * 0.36f, 48f, 0f);
        else if (_lines % 2 == 0) Point(face + toward * 1.25f + across * 0.4f + Vector3.Up * 0.02f, face - Vector3.Up * 0.24f, 48f, 0f);
        else Point(face + toward * 0.95f + across * 0.32f + Vector3.Up * 0.02f, face - Vector3.Up * 0.035f, 36f, 0f);
    }

    // Past one person's shoulder at the other's face
    private void Over(Vector3 back, Vector3 face, float side, float place)
    {
        Now = Shot.OverShoulder;
        Vector3 toward = Flat(face - back);
        Point(back - toward * 1.05f + toward.Cross(Vector3.Up) * side + Vector3.Up * 0.02f, face - Vector3.Up * 0.12f, 34f, place);
    }

    private void Point(Vector3 spot, Vector3 target, float angle, float place, bool walls = true)
    {
        Fov = angle;
        // Never behind a wall: come forward to where the view is free
        if (walls)
        {
            var ray = PhysicsRayQueryParameters3D.Create(target, spot, 1);
            ray.Exclude = Ignore;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(ray);
            if (hit.Count > 0) spot = (Vector3)hit["position"] + (target - spot).Normalized() * 0.12f;
        }
        LookAtFromPosition(spot, target);
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        RotateObjectLocal(Vector3.Up, Mathf.Atan(place * Mathf.Tan(Mathf.DegToRad(Fov / 2f)) * screen.X / screen.Y));
        MakeCurrent();
    }

    private static Vector3 Flat(Vector3 way) => (way with { Y = 0f }).Normalized();
}
