using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;

// The traps of the chapter, run by the same machines as those in buildings. Every one can be seen or heard before it strikes,
// and got past by looking, waiting or going round.
//   Floor 1   a plate in the middle of the landing sets off darts from the pillar beside it
//   Floor 2   blades swing across the safe way, plates set off the dart wall on the right, spikes come and go on the left
//   Floor 3   flames out of the stairs, then presses, then spikes
public partial class Chapter1
{
    private sealed record TrapSet(MachineTable Table, Material Stone, Node3D Floor, string Name) { public BuildingMachines Machines; public bool Short; }

    private TrapSet _cavern, _gallery, _ascent;
    public BuildingMachines CavernTraps => _cavern.Machines;
    public BuildingMachines GalleryTraps => _gallery.Machines;
    public BuildingMachines AscentTraps => _ascent.Machines;

    private const float South = Mathf.Pi, East = Mathf.Pi / 2f, West = -Mathf.Pi / 2f;      // ways a front can face: towards -Z, +X and -X
    private const float Shafts = Ground + 4f;                                               // height of the axles in the gallery

    private static float StepZ(int i) => 76f + i * 4.5f;                                    // along the stairs

    private TrapSet Run(MachineTable table, CaveKit kit, Node3D floor, string name)
    {
        var set = new TrapSet(table, kit.Masonry, floor, name);
        Start(set);
        return set;
    }

    private void Start(TrapSet set)
    {
        if (set.Machines != null) { set.Floor.RemoveChild(set.Machines); set.Machines.QueueFree(); }
        var machines = BuildingMachines.Of(set.Table, 1, _ => set.Stone);
        machines.Name = set.Name;
        machines.ProcessMode = ProcessModeEnum.Disabled;
        set.Floor.AddChild(machines);
        (set.Machines, set.Short) = (machines, false);
        // The companion and the soldiers of the band know their way about
        TrapHarm.Serve(machines, Player, who => who == Self || who.Body is ClassEnemy and not ClassAlly, Deal);
    }

    // Plates and spikes go with the flagstone they are in, and work again once the floor is whole
    private void LoseTraps(Vector3 top, float reach)
    {
        foreach (var set in new[] { _cavern, _gallery, _ascent })
        {
            Vector3 at = set.Machines.ToLocal(top);
            var gone = set.Machines.Parts.Values.Where(part => part.Type is "logic_plate" or "trap_spikes" && Mathf.Abs(part.Box.Position.Y - at.Y) < 0.3f
                && Mathf.Max(Mathf.Abs(part.At.X - at.X), Mathf.Abs(part.At.Z - at.Z)) <= reach).Select(part => part.Id).ToArray();
            if (gone.Length == 0) continue;
            set.Short = true;
            set.Machines.Drop(gone);
        }
    }

    private void MendTraps() { foreach (var set in new[] { _cavern, _gallery, _ascent }) if (set.Short) Start(set); }

    private void CavernTrap(CaveKit kit)
    {
        kit.Pillar(new(-6.2f, 0f, -25.5f), 0.9f, 2.6f);
        var table = new MachineTable();
        int plate = table.Add("logic_plate", new(0f, 0.01f, -25.5f));
        foreach (float y in new[] { 0.75f, 1.25f }) table.Link(plate, table.Add("trap_darts", new(-5.65f, y, -25.5f), East, 11.5f, 2f));
        _cavern = Run(table, kit, _upper, "CavernTraps");
    }

    private void GalleryTrap(CaveKit kit)
    {
        var table = new MachineTable();
        // Two blades on one axle under a stone beam. A water wheel behind the wall, which nobody sees, keeps them going
        const float x = -3.5f, first = 25.5f, second = 29f;
        table.Turn("mech_windmill", new(-14f, Shafts, first + 0.5f), Vector3.Left);
        table.Shaft(new(-13.25f, Shafts, first + 0.5f), new(x - 0.25f, Shafts, first + 0.5f));
        table.Turn("mech_gearbox", new(x, Shafts, first + 0.5f), Vector3.Up);
        table.Turn("mech_blade", new(x, Shafts, first), Vector3.Back, 3.5f, 1.05f);
        table.Shaft(new(x, Shafts, first + 0.75f), new(x, Shafts, second - 0.25f));
        table.Turn("mech_blade", new(x, Shafts, second), Vector3.Back, 3.5f, 1.05f);
        foreach (float z in new[] { first - 0.55f, second + 0.55f }) kit.Block(new(-5.6f, Shafts + 0.15f, z), new(4.9f, 0.7f, 0.55f), solid: true, moss: 0.8f);
        kit.Block(new(x, Shafts + 0.7f, (first + second) / 2f), new(1f, 0.5f, second - first + 1.7f), solid: true, moss: 0.9f);

        // The dart wall on the right: two plates before it, with room beside them
        int[] darts = [table.Add("trap_darts", new(7.2f, Ground + 0.8f, 32f), West, 3.6f, 1.5f), table.Add("trap_darts", new(7.2f, Ground + 1.3f, 32f), West, 3.6f, 1.5f)];
        foreach (float at in new[] { 4.3f, 6.4f })
        {
            int plate = table.Add("logic_plate", new(at, Ground + 0.01f, 31.8f));
            foreach (int dart in darts) table.Link(plate, dart);
        }

        // Spikes across the safe way, up and down for as long as anyone is here
        int clock = table.Add("logic_not", new(-8.4f, Ground + 2f, 36.5f));
        foreach (float z in new[] { 36f, 37f }) for (float at = -6.5f; at < -2f; at++) table.Link(clock, table.Add("trap_spikes", new(at, Ground, z), time: 2f));
        _gallery = Run(table, kit, _lower, "GalleryTraps");
    }

    private void AscentTrap(CaveKit kit)
    {
        var table = new MachineTable();
        int clock = table.Add("logic_not", new(-9f, FloorAt(StepZ(1)), StepZ(1)));
        // Flames out of the stairs, down them. The two sets keep different time, and there is room between any two
        for (int i = 0; i < 5; i++) table.Link(clock, table.Add("trap_flame", new(i * 2.2f - 4.4f, FloorAt(StepZ(2) - 2.6f) + 0.35f, StepZ(2) - 2.6f), South, 2.8f, i % 2 == 0 ? 2.4f : 1.6f));

        // Two presses under a lintel, driven from behind the rock
        float z = StepZ(3), y = FloorAt(z) + 0.3f, axle = y + 4.25f;
        table.Turn("mech_windmill", new(-14f, axle, z), Vector3.Left);
        table.Shaft(new(-13.25f, axle, z), new(-2.75f, axle, z));
        table.Shaft(new(-2.25f, axle, z), new(2.25f, axle, z));
        foreach (float x in new[] { -2.5f, 2.5f })
        {
            table.Turn("mech_gearbox", new(x, axle, z), Vector3.Back);
            table.Turn("mech_crusher", new(x, axle - 0.75f, z), Vector3.Up, 3f);
        }
        kit.Block(new(0f, axle + 0.65f, z), new(12.6f, 0.7f, 1.6f), solid: true, moss: 0.9f);
        foreach (int s in new[] { -1, 1 }) kit.Pillar(new(s * 5.4f, y, z), 0.8f, 4.6f);

        // Spikes over the whole width, every other one on the other beat
        for (int row = 0; row < 2; row++)
            for (int i = 0; i < 10; i++) table.Link(clock, table.Add("trap_spikes", new(i - 4.5f, FloorAt(StepZ(5) - 0.5f + row), StepZ(5) - 0.5f + row), time: (i / 2 + row) % 2 == 0 ? 2.6f : 1.8f));
        _ascent = Run(table, kit, _lower, "AscentTraps");
    }

    private void Traps()
    {
        foreach (var (machines, on) in new[] { (CavernTraps, Now == Phase.Floor1), (GalleryTraps, Now is Phase.Floor2 or Phase.Golem), (AscentTraps, Now is Phase.Gold or Phase.Floor3) })
        {
            var mode = on ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled;
            if (machines.ProcessMode != mode) machines.ProcessMode = mode;
        }
    }

    // Here a trap takes the delver's breath first and blood second. Everyone else gets it in full
    private void Deal(Combatant who, HitInfo blow)
    {
        if (who != Self) { who.Take(blow); return; }
        var (stamina, health) = Chapter1Rules.TrapHit(Self.Stamina, Chapter1Rules.TrapPower(blow.Damage));
        if (Self.Take(blow with { Damage = health, Burn = 0f }) != HitResult.Hit) return;
        Self.Stamina -= stamina;
        Say("Trap!", "Stamina first, blood second. Watch and listen before you step.");
    }
}
