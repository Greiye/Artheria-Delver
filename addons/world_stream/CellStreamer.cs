using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WorldStream;

// Something in a cell that has to be as it was left when the cell comes back: a door, a thing taken, somebody beaten
public interface ICellState
{
    Variant Save();
    void Load(Variant was);     // before _Ready
}

// Brings hand-made scenes in and out by distance. One scene to a cell, named cell_<x>_<z>.tscn, its corner at (x, z) * CellSize from here.
// A cell's direct children are what it is put in by, a few each frame: first the ones in the group "ground", then the rest in order.
// Follows the design of Cellblock (Liam J Hendricks, MIT), with a gap between coming and going, low-detail stand-ins and cells that are held.
public partial class CellStreamer : Node3D
{
    public enum Phase { Away, Reading, Entering, Here }

    [Export] public float CellSize { get; set; } = 64f;
    [Export] public float LoadWithin { get; set; } = 96f;       // metres from whoever is followed to the nearest edge of the cell
    [Export] public float UnloadBeyond { get; set; } = 128f;
    [Export] public float MustStand { get; set; } = 20f;        // closer than this its ground is there, whatever it costs
    [Export] public float FrameBudget { get; set; } = 1.5f;     // ms a frame spent on putting things in and taking them out
    [Export(PropertyHint.Dir)] public string Folder { get; set; } = "";
    [Export(PropertyHint.Dir)] public string FarFolder { get; set; } = "";      // far_<x>_<z>.res, a mesh each. May be missing

    public Func<Vector3> Follow { get; set; }                   // global
    public Func<IEnumerable<Vector3>> Hold { get; set; }        // whoever must not have the ground taken from under them. Global

    public event Action<Vector2I, Node3D> Entered;              // all of it is in
    public event Action<Vector2I, Node3D> Leaving;
    public float SlowestStep { get; private set; }              // ms, the most one frame has spent here. For tests and measuring
    public int Forced { get; private set; }                     // times the ground had to be waited for

    private sealed class Cell
    {
        public Vector2I At;
        public string Path;
        public Phase Phase;
        public Node3D Root;
        public MeshInstance3D Far;
        public readonly List<Node> Waiting = new();
    }

    private readonly Dictionary<Vector2I, Cell> _cells = new();
    private readonly Dictionary<string, Variant> _kept = new();
    private readonly List<Node> _leaving = new();
    private readonly System.Diagnostics.Stopwatch _clock = new();

    public IEnumerable<Vector2I> Cells => _cells.Keys;
    public Phase PhaseOf(Vector2I at) => _cells.TryGetValue(at, out var cell) ? cell.Phase : Phase.Away;
    public Node3D Root(Vector2I at) => _cells.GetValueOrDefault(at)?.Root;
    public Vector2I CellAt(Vector3 global) { Vector3 at = ToLocal(global); return new(Mathf.FloorToInt(at.X / CellSize), Mathf.FloorToInt(at.Z / CellSize)); }

    public override void _Ready()
    {
        ProcessPhysicsPriority = -100;      // the ground is in before anyone walks
        foreach (string file in ResourceLoader.ListDirectory(Folder))
        {
            var name = file.GetBaseName().Split('_');
            if (name is not ["cell", var x, var z] || file.GetExtension() != "tscn") continue;
            var cell = new Cell { At = new(x.ToInt(), z.ToInt()), Path = Folder.PathJoin(file) };
            _cells[cell.At] = cell;
            string far = FarFolder.PathJoin($"far_{x}_{z}.res");
            if (FarFolder == "" || !ResourceLoader.Exists(far)) continue;
            AddChild(cell.Far = new MeshInstance3D { Name = $"Far_{x}_{z}", Mesh = GD.Load<Mesh>(far), Position = Corner(cell.At), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
    }

    private Vector3 Corner(Vector2I at) => new(at.X * CellSize, 0f, at.Y * CellSize);

    private float Distance(Vector2I at, Vector3 local)
    {
        Vector3 low = Corner(at);
        return new Vector2(local.X - Mathf.Clamp(local.X, low.X, low.X + CellSize), local.Z - Mathf.Clamp(local.Z, low.Z, low.Z + CellSize)).Length();
    }

    // Everything round a place, now. For arriving somewhere, behind a black screen
    public void Settle(Vector3 global)
    {
        Vector3 at = ToLocal(global);
        foreach (var cell in _cells.Values) if (Distance(cell.At, at) < LoadWithin) Finish(cell);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Follow == null) return;
        _clock.Restart();
        Vector3 at = ToLocal(Follow());
        var held = Hold?.Invoke().Select(ToLocal).ToArray() ?? [];
        Cell next = null;
        float least = float.MaxValue;
        foreach (var cell in _cells.Values)
        {
            float far = Distance(cell.At, at), near = held.Length == 0 ? far : Mathf.Min(far, held.Min(h => Distance(cell.At, h)));
            if (near < MustStand) Stand(cell);
            if (cell.Phase == Phase.Away && far < LoadWithin) Ask(cell);
            else if (cell.Phase != Phase.Away && far > UnloadBeyond && near >= MustStand) { Remove(cell); continue; }
            if (cell.Phase is Phase.Reading or Phase.Entering && far < least) (next, least) = (cell, far);
        }
        // One cell at a time, the nearest first
        if (next is { Phase: Phase.Reading } && ResourceLoader.LoadThreadedGetStatus(next.Path) == ResourceLoader.ThreadLoadStatus.Loaded && _leaving.Count == 0) Open(next);
        else if (next is { Phase: Phase.Entering }) while (next.Waiting.Count > 0 && _clock.Elapsed.TotalMilliseconds < FrameBudget) Put(next);
        if (next is { Phase: Phase.Entering, Waiting.Count: 0 }) Done(next);
        while (_leaving.Count > 0 && _clock.Elapsed.TotalMilliseconds < FrameBudget)
        {
            var node = _leaving[^1];
            _leaving.RemoveAt(_leaving.Count - 1);
            if (IsInstanceValid(node)) node.Free();
        }
        SlowestStep = Mathf.Max(SlowestStep, (float)_clock.Elapsed.TotalMilliseconds);
    }

    public void ResetMeasure() => (SlowestStep, Forced) = (0f, 0);

    private static void Ask(Cell cell)
    {
        if (ResourceLoader.LoadThreadedRequest(cell.Path) == Error.Ok) cell.Phase = Phase.Reading;
    }

    // Read, and taken apart to be put in bit by bit
    private void Open(Cell cell)
    {
        var scene = cell.Phase == Phase.Reading ? (PackedScene)ResourceLoader.LoadThreadedGet(cell.Path) : GD.Load<PackedScene>(cell.Path);
        cell.Root = scene.Instantiate<Node3D>();
        cell.Root.Position = Corner(cell.At);
        foreach (var node in cell.Root.GetChildren())
        {
            cell.Root.RemoveChild(node);
            node.Owner = null;
            cell.Waiting.Add(node);
        }
        // Taken from the end, so what comes first goes last
        cell.Waiting.Reverse();
        var ground = cell.Waiting.Where(n => n.IsInGroup("ground")).ToArray();
        foreach (var node in ground) { cell.Waiting.Remove(node); cell.Waiting.Add(node); }
        AddChild(cell.Root);
        cell.Phase = Phase.Entering;
    }

    private void Put(Cell cell)
    {
        var node = cell.Waiting[^1];
        cell.Waiting.RemoveAt(cell.Waiting.Count - 1);
        foreach (var (state, key) in States(cell, node)) if (_kept.TryGetValue(key, out var was)) state.Load(was);
        cell.Root.AddChild(node);
    }

    private void Done(Cell cell)
    {
        cell.Phase = Phase.Here;
        if (cell.Far != null) cell.Far.Visible = false;
        Entered?.Invoke(cell.At, cell.Root);
    }

    private void Stand(Cell cell)
    {
        if (cell.Phase == Phase.Here || (cell.Phase == Phase.Entering && !cell.Waiting.Any(n => n.IsInGroup("ground")))) return;
        Forced++;
        if (cell.Phase != Phase.Entering) Open(cell);
        while (cell.Waiting.Any(n => n.IsInGroup("ground"))) Put(cell);
    }

    private void Finish(Cell cell)
    {
        if (cell.Phase == Phase.Here) return;
        if (cell.Phase != Phase.Entering) Open(cell);
        while (cell.Waiting.Count > 0) Put(cell);
        Done(cell);
    }

    private void Remove(Cell cell)
    {
        if (cell.Phase == Phase.Reading)
        {
            // It can't be called off; the scene is let go once it is in
            if (ResourceLoader.LoadThreadedGetStatus(cell.Path) != ResourceLoader.ThreadLoadStatus.Loaded) return;
            ResourceLoader.LoadThreadedGet(cell.Path);
            cell.Phase = Phase.Away;
            return;
        }
        if (cell.Phase == Phase.Here) Leaving?.Invoke(cell.At, cell.Root);
        foreach (var node in cell.Root.GetChildren()) foreach (var (state, key) in States(cell, node)) _kept[key] = state.Save();
        foreach (var node in cell.Root.GetChildren()) { cell.Root.RemoveChild(node); _leaving.Add(node); }
        _leaving.AddRange(cell.Waiting);
        cell.Waiting.Clear();
        _leaving.Add(cell.Root);
        cell.Root.Visible = false;
        cell.Root = null;
        cell.Phase = Phase.Away;
        if (cell.Far != null) cell.Far.Visible = true;
    }

    // One to a direct child, or one below it
    private static IEnumerable<(ICellState State, string Key)> States(Cell cell, Node node)
    {
        string key = $"{cell.At.X},{cell.At.Y}/{node.Name}";
        if (node is ICellState state) yield return (state, key);
        foreach (var child in node.GetChildren()) if (child is ICellState inner) yield return (inner, $"{key}/{child.Name}");
    }

    // What the cells remember, those that are here included. For the save file
    public Godot.Collections.Dictionary<string, Variant> Export()
    {
        foreach (var cell in _cells.Values.Where(c => c.Root != null))
            foreach (var node in cell.Root.GetChildren()) foreach (var (state, key) in States(cell, node)) _kept[key] = state.Save();
        return new(_kept);
    }

    // Before the first cell comes in
    public void Import(Godot.Collections.Dictionary<string, Variant> kept)
    {
        _kept.Clear();
        foreach (var (key, was) in kept) _kept[key] = was;
    }

    public override void _ExitTree()
    {
        foreach (var cell in _cells.Values) foreach (var node in cell.Waiting) node.QueueFree();
        foreach (var node in _leaving) if (IsInstanceValid(node)) node.QueueFree();
        _leaving.Clear();
    }
}
