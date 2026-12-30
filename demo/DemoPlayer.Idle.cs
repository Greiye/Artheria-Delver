using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Idle behaviour: with nothing pressed the player wanders to a node in the "idle_poi" group and drinks there
public partial class DemoPlayer
{
    public const string IdleGroup = "idle_poi";
    public IdleBrain Idling { get; } = new();

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey or InputEventMouseButton or InputEventJoypadButton
            || e is InputEventMouseMotion { Relative: var by } && by.LengthSquared() > 1f
            || e is InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f })
            Idling.Stop();
    }

    private Vector3 IdleWish(float dt, Vector2 input)
    {
        bool busy = input != Vector2.Zero || !IsOnFloor() || !Classes.Self.IsAlive || Classes.InCombat || Classes.Self.Crawling || Music.Threatened
            || WipVelocity != null || Weapons.Current != Weapon.None || Motor.IsRagdolling || Motor.IsFallen || Motor.IsFlipping || Motor.IsCrouching
            // A held button sends no events. Only asked about when about to set off, as the list is made anew each time
            || Idling.Due(dt) && InputMap.GetActions().Any(action => Input.IsActionPressed(action));
        busy |= Dog is not { Visible: true };       // it is a dog's bowl
        var spots = Idling.Due(dt) && !busy ? GetTree().GetNodesInGroup(IdleGroup).OfType<Node3D>().Select(n => n.GlobalPosition) : [];
        var way = Idling.Tick(dt, GlobalPosition, busy, spots);
        if (way == Vector3.Zero) return way;
        // Never off an edge
        Vector3 ahead = GlobalPosition + way * 0.6f;
        var ground = PhysicsRayQueryParameters3D.Create(ahead + Vector3.Up * 0.7f, ahead + Vector3.Down * 0.9f, CollisionMask, [GetRid()]);
        if (GetWorld3D().DirectSpaceState.IntersectRay(ground).Count > 0) return way;
        Idling.Stop();
        return Vector3.Zero;
    }
}
