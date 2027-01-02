using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// What a blow leaves on them: bruises, cuts and blood that fade, and a flinch. They come to no harm by it and carry on.
public partial class Townsfolk : IBystander
{
    public Vector3 Feet => GlobalPosition;
    public float Wide => 0.35f * Size;
    public bool Hard => false;
    public WoundMarks Marks { get; private set; }       // null until the first blow
    public Combatant Hurt { get; private set; }         // only a body with parts to hurt: nobody fights it and it never dies
    private Reel _reel;

    public bool Met(Vector3 from, Vector3 to, float thick, out Vector3 at)
    {
        at = to;
        if (!IsVisibleInTree() || _on != null) return false;
        Vector3 low = GlobalPosition + Vector3.Up * 0.15f, high = GlobalPosition + Vector3.Up * 1.65f * Size;
        var near = Geometry3D.GetClosestPointsBetweenSegments(from, to, low, high);
        at = near[0];
        return near[0].DistanceTo(near[1]) < 0.2f * Size + thick;
    }

    public void Mark(HitInfo hit)
    {
        if (!IsInsideTree() || !WoundMarks.Enabled) return;
        if (Hurt == null) Bare();
        // Nobody's blow, so that it teaches, frightens and provokes no one
        Hurt.Take(hit with { Source = null, NeverKills = true, Unblockable = true, Knockback = 0f, Floor = 0f, Stun = 0f, Poise = 0f, Burn = 0f, Slow = 0f, Root = 0f, Drain = 0f, BackstabMult = 1f });
        Hurt.Health = Hurt.MaxHealth;
        HitImpact.React(_reel, Hurt.LastHit, hit.Direction, Mathf.Clamp(0.2f + hit.Damage / 40f, 0.2f, 0.7f));
        if (hit.At is { } at) CombatFx.Burst(GetParent(), at, CombatFx.Blood, hit.Cuts ? 10 : 5, 3f, 0.08f);
    }

    private void Heal(float dt)
    {
        if (Hurt == null) return;
        Hurt.Wounds.Tick(dt);
        Hurt.Wounds.Mend(dt);
    }

    // The one mesh makes way for the soldier's own pieces, in the same colours: the marks are drawn for those
    private void Bare()
    {
        var skeleton = (Skeleton3D)FindChildren("*", "Skeleton3D", true, false)[0];
        skeleton.GetNode("Townsfolk").Free();
        var model = _soldier.Instantiate<Node3D>();
        CombatDummy.DressSoldier(model, Shirt, Pants);
        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var piece = (MeshInstance3D)node;
            piece.Owner = null;
            piece.GetParent().RemoveChild(piece);
            skeleton.AddChild(piece);
            piece.Skeleton = "..";
            piece.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        model.Free();
        skeleton.AddChild(_reel = new Reel());
        var body = new CharacterBody3D { Name = "Hurt", CollisionLayer = 0, CollisionMask = 0 };
        AddChild(body);
        body.AddChild(Hurt = new Combatant { Bystander = true, Body = body, MaxHealth = 1e6f, Size = Size, Height = 1.8f * Size });
        Marks = WoundMarks.On(Hurt, skeleton);
    }

    // What a bullet or a thrown knife finds
    private sealed partial class Flesh : StaticBody3D, IDamageable
    {
        public Townsfolk Who { get; init; }
        public float TakeHit(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, true);
        public float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) => Take(damage, point, direction, true, along);
        public float TakeBlow(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, false);

        private float Take(float damage, Vector3 point, Vector3 direction, bool cuts, Vector3? along = null)
        {
            if (Combatant.Peace?.Invoke(point) != true) Who.Mark(new HitInfo { Damage = damage, At = point, Direction = (direction with { Y = 0f }).Normalized(), Path = direction.Normalized(), Cuts = cuts, Along = along });
            return 0f;
        }
    }
}
