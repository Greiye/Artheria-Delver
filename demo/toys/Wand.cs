using Godot;
using ParkourClasses;

// Takes hold of a person or a loose thing and carries it wherever the camera looks. Let go of in a swing it keeps its speed; LT hurls it.
public class Wand : Toy
{
    public const float Range = 20f, Nearest = 2.6f, Furthest = 9f, Hurls = 21f, Heaviest = 250f;      // metres, m/s, kilograms
    private static readonly Color Glow = new(0.72f, 0.42f, 1f);

    public override ToyKind Kind => ToyKind.Wand;
    public override string Name => "Telekinesis wand";
    public override string Use => Holds ? "let go to drop" : "grab and carry (hold)";
    public override string Alt => Holds ? "hurl" : "shove";
    public CombatDummy Foe { get; private set; }
    public RigidBody3D Thing { get; private set; }
    public bool Holds => GodotObject.IsInstanceValid(Thing);

    private readonly MeshInstance3D _gem, _beam, _halo;
    private float _far, _wait;
    private bool _spent;        // hurled: the button has to come up before the next grab

    public Wand()
    {
        _gem = CombatFx.Shape(new SphereMesh { Radius = 0.04f, Height = 0.09f, RadialSegments = 6, Rings = 3 }, CombatFx.Glow(Glow), new(0f, 0.02f, -0.45f));
        _beam = CombatFx.Shape(new CylinderMesh { TopRadius = 0.025f, BottomRadius = 0.015f, Height = 1f, RadialSegments = 6, Rings = 1 }, CombatFx.Glow(new Color(Glow, 0.45f)));
        _halo = CombatFx.Shape(new SphereMesh { Radius = 0.62f, Height = 1.24f, RadialSegments = 16, Rings = 8 }, CombatFx.Glow(new Color(Glow, 0.07f)));
        (_beam.TopLevel, _halo.TopLevel, _beam.Visible, _halo.Visible) = (true, true, false, false);
        Model = Made(Tube(new(0f, 0.01f, -0.16f), 0.014f, 0.5f, Wood), Tube(new(0f, 0.01f, -0.4f), 0.024f, 0.04f, Brass, 0.4f), _gem, _beam, _halo);
        Muzzle = new(0f, 0.02f, -0.47f);
    }

    public override void Tick(float dt, bool use, bool useNow, bool alt, bool altNow)
    {
        _wait -= dt;
        if (!use) _spent = false;
        if (Thing != null && (!Holds || (Foe != null && (!GodotObject.IsInstanceValid(Foe) || !Foe.IsLimp)))) Drop();
        if (!Holds && altNow && _wait <= 0f) Push();
        if (!Holds && use && !_spent) Grab();
        if (Holds && !use) Drop();
        if (Holds && altNow) Hurl();
        if (Holds) Carry(dt);
        _beam.Visible = _halo.Visible = Holds;
        if (!Holds) return;
        Vector3 from = Tip, to = Thing.GlobalPosition;
        _beam.GlobalTransform = CombatFx.Along(from, to) * new Transform3D(Basis.FromScale(new(1f, from.DistanceTo(to), 1f)), Vector3.Zero);
        _halo.GlobalPosition = to;
    }

    private void Grab()
    {
        var seen = Look(Range, 0.35f);
        if (seen.Foe is { } foe)
        {
            if (!foe.GoLimp(Vector3.Up * 2f)) return;
            (Foe, Thing) = (foe, foe.Doll.Limb("Chest"));
            foe.Holders.Add(this);
            foe.Combatant.Frighten(0.3f);
        }
        else if (seen.What is RigidBody3D { Freeze: false } loose && loose.Mass <= Heaviest) Thing = loose;
        else return;
        _far = Mathf.Clamp(Thing.GlobalPosition.DistanceTo(Player.GlobalPosition), Nearest, Furthest);
        Sound("spell_cast", Thing.GlobalPosition, 2f);
    }

    private void Carry(float dt)
    {
        var camera = Player.Camera.Camera;
        Vector3 way = -camera.GlobalBasis.Z, chest = Player.GlobalPosition + Vector3.Up * 1.4f;
        Vector3 goal = camera.GlobalPosition + way * (Mathf.Max(0f, (chest - camera.GlobalPosition).Dot(way)) + _far);
        Vector3 change = (goal - Thing.GlobalPosition) * 7f;
        change = change.LimitLength(17f) - Thing.LinearVelocity;
        Vector3 floats = Vector3.Up * 9.8f * dt;
        if (Foe != null) { Foe.Doll.Shove(change * 0.35f, Thing, 0.75f); Foe.Doll.Shove(floats); }
        else { Thing.Sleeping = false; Thing.LinearVelocity += change * 0.35f + floats; Thing.AngularVelocity *= 0.97f; }
    }

    private void Drop()
    {
        if (GodotObject.IsInstanceValid(Foe)) Foe.Holders.Remove(this);
        (Foe, Thing) = (null, null);
    }

    private void Hurl()
    {
        Vector3 from = Thing.GlobalPosition, way = (Look(40f, 0f, Foe).At - from).Normalized();
        if (way.Dot(-Player.Camera.Camera.GlobalBasis.Z) < 0.3f) way = -Player.Camera.Camera.GlobalBasis.Z;
        Vector3 speed = way * Hurls + Vector3.Up * 1.5f;
        if (Foe != null) { foreach (var body in Foe.Doll.Bodies) body.LinearVelocity = speed; }
        else Thing.LinearVelocity = speed;
        CombatFx.Ring(World, from, 1.2f, Glow, 0.3f, way);
        Sound("spell_blink", from, 3f);
        Player.Camera.Knock(0.3f);
        Drop();
        (_spent, _wait) = (true, 0.4f);
    }

    // With nothing held: everyone close ahead goes flying
    private void Push()
    {
        _wait = 0.8f;
        Vector3 way = -Player.Camera.Camera.GlobalBasis.Z, flat = (way with { Y = 0f }).Normalized(), from = Player.GlobalPosition + Vector3.Up;
        CombatFx.Ring(World, Tip, 2.2f, Glow, 0.35f, way);
        Sound("spell_burst", Tip, 2f);
        foreach (var foe in Area.Within(Self, from + flat * 2.5f, 3f))
            if (foe.Body is CombatDummy dummy && flat.Dot(((Area.Middle(foe) - from) with { Y = 0f }).Normalized()) > 0.3f) dummy.GoLimp(flat * 9f + Vector3.Up * 3.5f, Vector3.Up.Cross(flat) * -3f);
    }

    public override void PutAway() => Drop();
}
