using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;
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

    // The floor it goes off on gets half, or every spell cast indoors would drop its caster into the cellar
    public const float Underfoot = 0.5f;
    public void TakeBlast(Vector3 at, float radius, float damage, float arc, Vector3 facing) => _building.Damage(at, damage, radius, arc, facing, at.Y - 0.05f, Underfoot);

    public bool IsSolidAt(Vector3 point, Vector3 direction) => _building.IsSolidAt(point, direction);
}

// What the player hears of it, and what it does to whoever was holding on
public partial class DemoPlayer
{
    private void SetUpWalls()
    {
        Building.AnyBroke += WallsBroke;
        Building.AnyFalling += WallsFall;
        StoneFloor.Broke += StoneBroke;
        TreeExiting += () =>
        {
            Building.AnyBroke -= WallsBroke;
            Building.AnyFalling -= WallsFall;
            StoneFloor.Broke -= StoneBroke;
        };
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
        if (Motor.IsOnLedge ? Motor.HeldHandhold == null && !building.IsSolidAt(Motor.LedgePoint + Vector3.Down * 0.05f, -Motor.LedgeNormal) : Motor.IsOnBar || Motor.IsOnZip || Motor.IsOnPole || Motor.IsOnPipe || Motor.IsBalancing) Motor.LetGo();
    }

    private const float Weight = 25f, Heaviest = 90f;       // health it takes per m3 that comes down at full speed, and at most
    private readonly Dictionary<ulong, HashSet<Combatant>> _under = new();

    // On whoever's head it comes down, friend or foe, once for each piece
    private void WallsFall(Building building, FallingBlocks piece)
    {
        ulong id = piece.GetInstanceId();
        if (piece.Speed > 1.5f)
            foreach (var one in Combatant.All.ToArray())
            {
                if (!one.IsAlive || one.Body == null) continue;
                Vector3 feet = one.Body.GlobalPosition;
                if (!piece.Covers(feet + Vector3.Up * 1.7f * one.Size, 0.25f) && !piece.Covers(feet + Vector3.Up * one.Size, 0.25f)) continue;
                if (!_under.TryGetValue(id, out var hit)) _under[id] = hit = new();
                if (!hit.Add(one)) continue;
                float hard = Mathf.Min((8f + piece.Volume * Weight) * Mathf.Min(piece.Speed / 6f, 1f), Heaviest);
                one.Take(new HitInfo { Damage = hard, Unblockable = true, Knockback = 0f, Poise = hard, Floor = hard > 30f ? 1.2f : 0f });
            }
        if (!piece.Landed) return;
        _under.Remove(id);
        HitSounds.Play("slam", piece.Middle, Mathf.Min(piece.Volume - 2f, 6f), 0.7f);
        float near = piece.Middle.DistanceTo(GlobalPosition);
        if (piece.Volume > 0.5f && near < 14f) Camera.Knock(Mathf.Min(piece.Volume * 0.3f, 1f) * (1f - near / 14f));
    }

    private void StoneBroke(Vector3 at, float reach)
    {
        HitSounds.Play("bullet_stone", at, 3f, 0.75f);
        HitSounds.Play("slam", at, 0f, 0.8f);
    }
}
