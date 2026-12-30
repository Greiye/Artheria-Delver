using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// Paving of the temple whose flagstones can be broken, each as hard as a stone block of a building. Under them is solid rock, a
// metre down: a broken floor is a hole to climb out of, never a way out of the level. Whole, it is one box and one mesh, as before.
public partial class StoneFloor : StaticBody3D, IStructure
{
    public static event Action<Vector3, float> Broke;       // the middle of a flagstone's top, in the world, and how far it reaches
    public static event Action Mended;                      // all of them are whole again

    public const float Deep = 1f;
    private const float Rows = 0.5f;        // m of a building's block, whose health a flagstone has

    private readonly CaveKit.Stones _look;
    private readonly Material _stone, _rock;
    private readonly Vector3 _corner, _size;        // of the whole floor, from its lowest corner
    private readonly int _wide, _long;
    private readonly float[] _harm;
    private readonly bool[] _gone;
    private MeshInstance3D _mesh;
    private bool _due, _under;

    private static readonly BuildingStrength Strength = BuildingStrength.Of("stone");
    public static float Health => Strength.HealthOf(Vector3.One * Rows, "block") * Mathf.Max(Building.Rules.Toughness, 0.01f);

    public int Count => _harm.Length;
    public int Broken => _gone.Count(gone => gone);
    public object Whole => this;

    private StoneFloor() { }

    internal StoneFloor(CaveKit.Stones look, Material stone, Material rock, Vector3 corner, Vector3 size, int wide, int along)
    {
        (_look, _stone, _rock, _corner, _size, _wide, _long) = (look, stone, rock, corner, size, wide, along);
        (_harm, _gone) = (new float[wide * along], new bool[wide * along]);
        AddShape(corner + size * 0.5f, size);
        AddChild(_mesh = new MeshInstance3D { Mesh = look.Mesh(null, null), MaterialOverride = stone });
        AddToGroup("stone_floors");
    }

    // --- being hit

    public float TakeHit(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, BuildingBlow.Blunt);
    public float TakeBlow(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, BuildingBlow.Blunt);
    public float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) => Take(damage, point, direction, BuildingBlow.Cut);
    public float TakePierce(float damage, Vector3 point, Vector3 direction, float depth) => Take(damage, point, direction, BuildingBlow.Pierce);

    public void TakeBlast(Vector3 at, float radius, float damage, float arc, Vector3 facing)
    {
        Vector3 local = ToLocal(at);
        for (int i = 0; i < _harm.Length; i++)
        {
            float far = ((local - Middle(i)).Abs() - Tile * 0.5f).Max(Vector3.Zero).Length();
            if (far <= radius) Wear(i, damage * BuildingWall.Underfoot * (1f - 0.5f * far / radius), BuildingBlow.Blast);
        }
    }

    public bool IsSolidAt(Vector3 point, Vector3 direction) => !_gone[At(point, direction)];
    public float HealthAt(Vector3 point) => At(point, Vector3.Zero) is var i && _gone[i] ? 0f : 1f - _harm[i] / Health;

    private float Take(float damage, Vector3 point, Vector3 way, BuildingBlow blow)
    {
        Wear(At(point, way), damage, blow);
        return 0f;
    }

    private Vector3 Tile => new(_size.X / _wide, _size.Y, _size.Z / _long);
    private Vector3 Middle(int i) => _corner + new Vector3(i / _long + 0.5f, 0.5f, i % _long + 0.5f) * Tile;

    private int At(Vector3 point, Vector3 way)
    {
        Vector3 at = (ToLocal(point + way.Normalized() * 0.04f) - _corner) / Tile;
        return Mathf.Clamp((int)at.X, 0, _wide - 1) * _long + Mathf.Clamp((int)at.Z, 0, _long - 1);
    }

    private static int Stage(float harm) => Mathf.Min(2, (int)(harm / Health * 3f));

    private void Wear(int i, float damage, BuildingBlow blow)
    {
        float harm = Strength.Harm(damage, blow);
        if (!Building.Rules.Breakable || _gone[i] || harm <= 0f) return;
        int was = Stage(_harm[i]);
        _harm[i] += harm;
        _gone[i] = _harm[i] >= Health;
        if (_gone[i])
        {
            Vector3 middle = Middle(i), top = ToGlobal(middle + Vector3.Up * _size.Y * 0.5f);
            Building.Chips(this, new(Basis.Identity, middle), Tile, new(0.42f, 0.42f, 0.38f));
            Broke?.Invoke(top, Mathf.Max(Tile.X, Tile.Z) * 0.5f);
        }
        else if (Stage(_harm[i]) == was) return;
        if (!_due) { _due = true; Callable.From(Settle).CallDeferred(); }
    }

    // --- showing it, and standing on it

    private void Settle()
    {
        _due = false;
        _mesh.Mesh = _look.Mesh(_gone, Array.ConvertAll(_harm, harm => 1f - 0.22f * Stage(harm)));
        foreach (var node in GetChildren()) if (node is CollisionShape3D) { RemoveChild(node); node.QueueFree(); }
        bool any = Array.IndexOf(_gone, true) >= 0;
        // Rows of what is left. Whole, it is all one box
        if (!any) AddShape(_corner + _size * 0.5f, _size);
        else
            for (int x = 0; x < _wide; x++)
                for (int z = 0; z < _long; z++)
                {
                    if (_gone[x * _long + z]) continue;
                    int from = z;
                    while (z + 1 < _long && !_gone[x * _long + z + 1]) z++;
                    Vector3 a = Middle(x * _long + from), b = Middle(x * _long + z);
                    AddShape((a + b) * 0.5f, Tile with { Z = (z - from + 1) * Tile.Z });
                }
        if (!any) return;
        var bed = new Vector3(_corner.X + _size.X * 0.5f, _corner.Y + _size.Y - Mathf.Max(Deep, _size.Y) - 0.5f, _corner.Z + _size.Z * 0.5f);
        AddShape(bed, _size with { Y = 1f });
        if (_under) return;
        _under = true;
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = _size with { Y = 1f } }, Position = bed, MaterialOverride = _rock });
    }

    private void AddShape(Vector3 at, Vector3 size) => AddChild(new CollisionShape3D { Position = at, Shape = new BoxShape3D { Size = size } });

    // Every floor below this node as it was. Whoever is down in a hole is put on top of it
    public static void Mend(Node root)
    {
        bool any = false;
        foreach (var floor in root.GetTree().GetNodesInGroup("stone_floors").OfType<StoneFloor>())
        {
            if (!root.IsAncestorOf(floor) || !floor._harm.Any(harm => harm > 0f)) continue;
            any = true;
            foreach (var one in Combatant.All)
            {
                if (one.Body == null) continue;
                Vector3 at = floor.ToLocal(one.Body.GlobalPosition) - floor._corner;
                float top = floor._size.Y;
                if (at.X < 0f || at.Z < 0f || at.X > floor._size.X || at.Z > floor._size.Z || at.Y > top - 0.05f || at.Y < top - Mathf.Max(Deep, top) - 0.3f) continue;
                if (floor._gone[floor.At(one.Body.GlobalPosition, Vector3.Zero)]) one.Body.GlobalPosition += Vector3.Up * (top - at.Y + 0.05f);
            }
            Array.Clear(floor._harm);
            Array.Clear(floor._gone);
            floor.Settle();
        }
        if (any) Mended?.Invoke();
    }
}
