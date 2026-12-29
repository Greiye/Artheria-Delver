using System.Collections.Generic;
using BuildingModule;
using Godot;
using ParkourWeapons;

// One body of a building, as the weapons see it. It passes everything on to the building, which knows its blocks and their health.
public partial class BuildingWall : StaticBody3D, IStructure
{
    private Building _building;

    public static StaticBody3D Of(Building building) => new BuildingWall { _building = building };

    public object Whole => _building;

    public float TakeHit(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, BuildingBlow.Blunt);
    public float TakeBlow(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, BuildingBlow.Blunt);
    public float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) => Take(damage, point, direction, BuildingBlow.Cut);
    public float TakePierce(float damage, Vector3 point, Vector3 direction, float depth) => Take(damage, point, direction, BuildingBlow.Pierce);

    private float Take(float damage, Vector3 point, Vector3 way, BuildingBlow blow)
    {
        _building.Hit(point, way, damage, blow);
        return 0f;
    }

    // Not the floor it goes off on, or every spell cast indoors would drop its caster into the cellar
    public void TakeBlast(Vector3 at, float radius, float damage, float arc, Vector3 facing) => _building.Damage(at, damage, radius, arc, facing, at.Y - 0.05f);

    public bool IsSolidAt(Vector3 point, Vector3 direction) => _building.IsSolidAt(point, direction);
}

// What the player hears of it, and what it does to whoever was holding on
public partial class DemoPlayer
{
    private void SetUpWalls()
    {
        Building.AnyBroke += WallsBroke;
        TreeExiting += () => Building.AnyBroke -= WallsBroke;
    }

    private void WallsBroke(Building building, IReadOnlyList<BrokenBlock> blocks)
    {
        Vector3 middle = Vector3.Zero, chest = GlobalPosition + Vector3.Up;
        bool near = false;
        foreach (var block in blocks)
        {
            middle += block.At / blocks.Count;
            near |= block.At.DistanceTo(chest) < block.Size.Length() * 0.5f + 1.3f;
        }
        bool wood = blocks[0].Surface is "wood" or "grass";
        HitSounds.Play(wood ? "hammer_wood" : "bullet_stone", middle, 3f, 0.75f);
        HitSounds.Play("slam", middle, blocks.Count > 3 ? 2f : -4f, wood ? 0.95f : 0.8f);
        if (!near) return;
        if (Motor.IsOnLedge ? Motor.HeldHandhold == null && !building.IsSolidAt(Motor.LedgePoint + Vector3.Down * 0.05f, -Motor.LedgeNormal) : Motor.IsOnBar || Motor.IsOnPole || Motor.IsOnPipe || Motor.IsBalancing) Motor.LetGo();
    }
}
