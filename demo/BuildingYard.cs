using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;

// Parkour through buildings made in the BuildingModule sandbox: a yard of its obstacles north of the test course, and a
// place beyond it for any building of your own. Drop a .building.json on the window, or start with "-- --building=<path>".
public partial class BuildingYard : Node3D
{
    public const string YardFile = "res://demo/buildings/parkour-yard.building.json";
    private static readonly Vector3 Yard = new(0f, 0f, -67f);

    // Buildings with working machines and traps, made in Artheria-Architect. Each has a stand at the yard's way in
    public static readonly (string Name, string File)[] Machined =
        [("Trap hall", "trap-hall"), ("Machine hall", "machine-hall"), ("Vault", "vault"), ("Castle", "castle"), ("Pools", "pools"),
         ("Crane yard", "crane-yard"), ("Water mill", "water-mill"), ("Bakery", "bakery"), ("Engine house", "engine-house")];
    private static readonly Vector3 Stands = Yard + new Vector3(0f, 0f, 22.5f);

    [Export] public DemoPlayer Player { get; set; }

    public Building Visitor { get; private set; }

    private Warehouse _hall;

    // The yard's own markers say where to stand and what to try, always facing +Z
    public static TestStations.Station[] Stations()
    {
        try
        {
            return BuildingFile.Parse(FileAccess.GetFileAsString(YardFile)).Markers.Where(m => m.Kind == "station")
                .Select(m => new TestStations.Station("Building yard: " + m.Text("title"), m.Text("hint"), (int)m.Number("rating", 8f), Yard + m.Position + Vector3.Up * 0.1f, Mathf.Pi))
                .Append(new("Building yard: Machines and traps", "Press {interact} at a stand to go to a building whose levers, doors, lifts, cranes, mills, steam engines and traps work, or to pools of water, lava and acid. The traps, lava and acid hurt", 8, Stands + new Vector3(0f, 0.1f, 3f), 0f)).ToArray();
        }
        catch (Exception e)
        {
            GD.PushError($"{YardFile}: {e.Message}");
            return Array.Empty<TestStations.Station>();
        }
    }

    public override void _Ready()
    {
        AddChild(new Warehouse { Name = "YardHall", Size = new(72f, 12f, 50f), Position = Yard + Vector3.Down * 0.01f, OpenSouth = true });   // joins the main one
        var yard = new Building { Name = "Yard", File = YardFile, Position = Yard, MakeBody = BuildingWall.Of };
        AddChild(yard);
        HangLines(yard);
        for (int i = 0; i < Machined.Length; i++)
        {
            var (name, file) = Machined[i];
            Vector3 at = Stands + new Vector3((i - (Machined.Length - 1) * 0.5f) * 2.5f, 0f, 0f);
            YardSign.Pedestal(this, at, 0.95f);
            AddChild(new Interactable { Position = at, AnchorHeight = 1.5f, Prompt = () => $"Go to the {name.ToLowerInvariant()}", Act = () => Visit($"res://demo/buildings/{file}.building.json") });
        }
        GetWindow().FilesDropped += OnDropped;
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--building=")) { string path = arg["--building=".Length..]; Callable.From(() => Visit(path)).CallDeferred(); }
    }

    public override void _ExitTree() => GetWindow().FilesDropped -= OnDropped;

    private void OnDropped(string[] files)
    {
        if (files.FirstOrDefault(f => f.EndsWith(".json")) is { } path) Visit(path);
    }

    // Puts a building on its own ground and the player in front of its door
    public bool Visit(string path)
    {
        var next = new Building { Name = "Visitor", MakeBody = BuildingWall.Of };
        AddChild(next);
        if (!next.Load(path))
        {
            RemoveChild(next);
            next.QueueFree();
            Player.Task = $"{path.GetFile()} is not a building file";
            return false;
        }
        foreach (Node old in new Node[] { Visitor, _hall }) if (old != null) { RemoveChild(old); old.QueueFree(); }
        Visitor = next;
        HangLines(next);
        TrapHarm.Wire(next, Player);
        LiquidHarm.Wire(next);
        Vector3 size = next.Data.Size, middle = new(0f, 0f, -108f - size.Z * 0.5f);
        next.Position = middle;
        AddChild(_hall = new Warehouse { Size = new(size.X + 24f, Mathf.Max(12f, size.Y + 8f), size.Z + 24f), Position = middle });
        Player.Task = $"{next.Data.Name}, from the BuildingModule";
        Player.GoTo(middle + new Vector3(0f, 0.1f, -size.Z * 0.5f - 4f), Mathf.Pi, Player.Motor.Row.Rating);
        return true;
    }

    // The loader only draws zip lines; these can be ridden
    private static void HangLines(Building building)
    {
        var lines = new List<ParkourMovement.ZipLine>();
        void Hang()
        {
            lines.Clear();
            foreach (var (from, to) in building.Cables.ToArray())
            {
                var line = new ParkourMovement.ZipLine { Position = from, End = to - from };
                lines.Add(line);
                building.AddChild(line);
            }
        }
        Hang();
        building.Repaired += Hang;          // it took them down with the rest
        building.BlocksBroken += blocks =>
        {
            foreach (var block in blocks.Where(b => b.Part == "zipLine"))
                if (lines.Find(l => Geometry3D.GetClosestPointToSegment(block.At, l.GlobalPosition, l.ToGlobal(l.End)).DistanceTo(block.At) < 0.1f) is { } cut) { lines.Remove(cut); cut.QueueFree(); }
        };
    }
}
