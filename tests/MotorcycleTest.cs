using System;
using System.Threading.Tasks;
using Godot;
using Rideables;
using SteamMotorcycles;

// The motorcycle by itself on a plain floor: how it goes, leans, slides, jumps and falls. Getting on it as the player is in rideables_test.
public partial class MotorcycleTest : Node3D
{
    private int _failed, _checked;
    private SteamMotorcycle _bike;
    private Node3D _rider;
    private Vector3? _thrown;
    private float _hard;

    private void Check(string name, bool ok, string detail = "")
    {
        _checked++;
        if (!ok) _failed++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : $"  ({detail})")}");
    }

    private async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    private const float Dt = 1f / 60f;

    private StaticBody3D Block(Vector3 at, Vector3 size, float tilt = 0f)
    {
        var body = new StaticBody3D { Position = at, RotationDegrees = new(tilt, 0f, 0f) };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
        return body;
    }

    private async Task Fresh(Vector3 at)
    {
        _bike?.Free();
        AddChild(_bike = new SteamMotorcycle { Position = at });
        (_thrown, _hard) = (null, 0f);
        _bike.Threw += v => _thrown = v;
        _bike.Fell += h => _hard = h;
        for (int i = 0; i < 10; i++) await Frame();
        _bike.Enter(_rider);
    }

    // way: degrees on the compass of the floor, 0 is -Z, left is positive
    private static DriveInput To(float way, bool fast = false, float push = 1f) => new(new Vector2(-Mathf.Sin(Mathf.DegToRad(way)), -Mathf.Cos(Mathf.DegToRad(way))) * push, fast, 0f);
    private static readonly DriveInput Hands = new(Vector2.Zero, false, 0f);

    private async Task Ride(float seconds, Func<DriveInput> input, Func<bool> until = null)
    {
        for (int i = 0; i < seconds * 60f; i++)
        {
            await Frame();
            if (_bike.Occupied) _bike.Drive(input(), Dt);
            if (until?.Invoke() == true) return;
        }
    }

    private float Deg(float r) => Mathf.RadToDeg(r);

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check("no exception", false, e.ToString()); }
        GD.Print(_failed == 0 ? $"ALL PASSED ({_checked})" : $"{_failed} of {_checked} FAILED");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        Engine.MaxFps = 0;
        AddChild(_rider = new Node3D());
        Block(new(0f, -0.5f, 0f), new(1200f, 1f, 1200f));

        // Going and stopping
        await Fresh(new(0f, 0.05f, 0f));
        Check("stands on its stand", _bike.IsOnFloor() && Deg(_bike.Lean) is > 5f and < 12f && !_bike.Down, $"{Deg(_bike.Lean):0}°");
        await Ride(5f, () => To(0f));
        Check("cruises at 10 m/s", Mathf.Abs(_bike.Speed - 10f) < 0.4f, $"{_bike.Speed:0.0}");
        float took = 0f;
        await Ride(16f, () => To(0f, true), () => { took += Dt; return _bike.Speed > 19f; });
        await Ride(4f, () => To(0f, true));
        Check("tops out near 70 km/h", _bike.Speed * 3.6f is > 67f and < 73f, $"{_bike.Speed * 3.6f:0} km/h, {took:0.0} s from cruising");
        float z = _bike.Position.Z;
        await Ride(5f, () => To(180f), () => _bike.Speed < 0.5f);
        float room = z - _bike.Position.Z;
        Check("brakes from top speed in a straight line", _bike.Speed < 0.5f && room is > 18f and < 32f && !_bike.Down, $"{room:0} m");
        await Ride(12f, () => To(180f, false, 0.5f), () => _bike.Speed > 2f && Mathf.Abs(Mathf.AngleDifference(_bike.Rotation.Y, Mathf.Pi)) < 0.1f);
        Check("backs round to where the stick points", Mathf.Abs(Mathf.AngleDifference(_bike.Rotation.Y, Mathf.Pi)) < 0.1f && _bike.Speed > 0f, $"{Deg(_bike.Rotation.Y):0}°");

        // Leaning
        foreach (var (fast, name) in new[] { (false, "cruising"), (true, "at top speed") })
        {
            await Fresh(new(0f, 0.05f, 0f));
            await Ride(fast ? 12f : 4f, () => To(0f, fast));
            float most = 0f, first = 0f, over = 0f;
            for (int i = 0; i < 420; i++)
            {
                await Ride(Dt, () => To(90f, fast));
                if (i == 5) first = Deg(_bike.Rotation.Y);
                most = Mathf.Max(most, Deg(_bike.Lean));
                over = Mathf.Max(over, Deg(_bike.Rotation.Y) - 90f);
            }
            Check($"{name}: leans into a left turn and comes out of it upright, without falling", most is > 25f and < 43f && first < 6f && Mathf.Abs(Deg(_bike.Lean)) < 2f && Mathf.Abs(Deg(_bike.Rotation.Y) - 90f) < 3f && over < 10f && !_bike.Down, $"lean {most:0}°, over by {over:0.0}°, ends {Deg(_bike.Rotation.Y):0}°");
        }
        await Fresh(new(0f, 0.05f, 0f));
        await Ride(3f, () => To(0f));
        await Ride(0.6f, () => To(-90f));
        Check("and the other way to the right", _bike.Lean < -0.3f && _bike.Rotation.Y < -0.1f);

        // Weaving at speed, five minutes of it in short
        await Fresh(new(0f, 0.05f, 0f));
        int f = 0;
        await Ride(30f, () => To(80f * Mathf.Sin(f++ * 0.05f), true));
        Check("weaving hard on a dry road never throws one", !_bike.Down && _thrown == null, $"slide {_bike.Slide:0.00}");

        // Sliding out
        async Task<float> Grassy(float hold)
        {
            await Fresh(new(0f, 0.05f, 0f));
            await Ride(12f, () => To(0f, true));
            _bike.Grip = _ => 0.7f;
            float worst = 0f;
            await Ride(hold, () => To(_bike.Rotation.Y * 57.3f + 80f, true), () => { worst = Mathf.Max(worst, _bike.Slide); return _bike.Down; });
            if (!_bike.Down) await Ride(2.5f, () => To(Deg(_bike.Rotation.Y), true));
            return worst;
        }
        await Grassy(4f);
        Check("held in a hard turn on grass it slides out and throws the rider", _bike.Down && _thrown != null && !_bike.Occupied, $"{_hard:0} m/s");
        float slid = await Grassy(0.8f);
        Check("eased off in time it is caught", !_bike.Down && slid > 0.05f && _bike.Slide < 0.01f, $"slide got to {slid:0.00}");

        // Walls
        var wall = Block(new(0f, 2f, -60f), new(20f, 4f, 1f));
        await Fresh(new(0f, 0.05f, 0f));
        await Ride(8f, () => To(0f), () => _bike.Down);
        Check("into a wall at 10 m/s: over the bars", _bike.Down && _thrown is { } v && v.Z < -3f && v.Y > 1.5f, $"{_hard:0.0} m/s, thrown {_thrown}");
        await Ride(3f, () => Hands);
        Check("lies on its side and still, before the wall", Mathf.Abs(Deg(_bike.Lean)) > 60f && _bike.Speed == 0f && _bike.Position.Z > -59.5f, $"{Deg(_bike.Lean):0}°, z {_bike.Position.Z:0.0}");
        Check("nobody gets on it like that", !_bike.CanEnter(_rider));
        Check("it can be picked up", _bike.PickUp());
        await Ride(1.6f, () => Hands);
        Check("then stands again and can be ridden", _bike.CanEnter(_rider) && Deg(_bike.Lean) is > 5f and < 12f);
        await Fresh(new(0f, 0.05f, -45f));
        await Ride(4f, () => To(0f, false, 0.5f));
        Check("into it at walking pace: only stops", !_bike.Down && _bike.Occupied && _bike.Speed < 0.5f, $"{_bike.Speed:0.0} m/s");
        await Ride(6f, () => To(180f, false, 0.5f));
        Check("and backs away from it", _bike.Position.Z > -53f && !_bike.Down, $"z {_bike.Position.Z:0.0}");
        wall.Free();
        wall = Block(new(-3f, 2f, -60f), new(1f, 4f, 120f));
        await Fresh(new(0f, 0.05f, -20f));
        await Ride(5f, () => To(15f));
        Check("along a wall it scrapes past", !_bike.Down && _bike.Position.X > -2.6f && _bike.Position.Z < -40f, $"{_bike.Position}");
        wall.Free();

        // Jumps
        var ramp = Block(new(0f, 0.6f, -80f), new(4f, 0.4f, 8f), 14f);
        await Fresh(new(0f, 0.05f, 0f));
        float high = 0f; bool flew = false;
        await Ride(12f, () => To(0f, true), () => { high = Mathf.Max(high, _bike.Position.Y); flew |= _bike.Airborne; return _bike.Position.Z < -130f; });
        Check("a jump off a ramp is landed", flew && high > 1.6f && !_bike.Down && _bike.Speed > 12f, $"{high:0.0} m up, {_bike.Speed:0.0} m/s, down {_bike.Down}");
        ramp.Free();
        foreach (var (up, falls) in new[] { (2.5f, false), (6f, true) })
        {
            var ledge = Block(new(0f, up * 0.5f, 0f), new(10f, up, 60f));
            await Fresh(new(0f, up + 0.05f, 0f));
            await Ride(9f, () => To(0f), () => _bike.Down || _bike.Position.Z < -60f);
            Check($"off a {up:0.0} m ledge it {(falls ? "falls" : "is held")}", _bike.Down == falls && (_thrown != null) == falls, $"at {_bike.Position}");
            ledge.Free();
        }

        // Hills
        var hill = Block(new(0f, 6f, -60f), new(12f, 1f, 100f), 14f);
        await Fresh(new(0f, 0.05f, 0f));
        await Ride(9f, () => To(0f), () => _bike.Position.Y > 8f);
        Check("climbs a hill, nose up", _bike.Position.Y > 8f && Deg(_bike.Pitch) is > 10f and < 18f && _bike.Speed > 5f, $"{_bike.Position.Y:0.0} m, {Deg(_bike.Pitch):0}°, {_bike.Speed:0.0} m/s");
        await Ride(4f, () => Hands);
        Vector3 stands = _bike.Position;
        await Ride(3f, () => Hands);
        Check("stops on it and does not roll back", _bike.Position.DistanceTo(stands) < 0.1f, $"{_bike.Position.DistanceTo(stands):0.00} m");
        hill.Free();

        // Left while it goes, and lost in the water
        await Fresh(new(0f, 0.05f, 0f));
        await Ride(3f, () => To(0f));
        _bike.Leave();
        await Ride(8f, () => Hands);
        Check("left at speed it runs on and falls over", _bike.Down && _bike.Speed == 0f && _thrown == null);
        await Fresh(new(0f, 0.05f, 0f));
        _bike.Sinks = at => at.Z < -50f;
        await Ride(10f, () => To(0f), () => !_bike.Occupied);
        await Ride(1f, () => Hands);
        Check("in deep water it is back on dry land and the rider is off", _thrown != null && _bike.Position.Z is > -45f and < -10f && !_bike.Down && _bike.CanEnter(_rider), $"z {_bike.Position.Z:0}");

        // An engine of its own
        await Fresh(new(0f, 0.05f, 0f));
        var boiler = _bike.Engine.Boiler;
        await Ride(20f, () => To(0f));
        Check("cruising, the fire keeps up with it", boiler.Pressure > 9f, $"{boiler.Pressure:0.0} bar, tank {boiler.TankLevel * 100f:0}%, coal {boiler.BunkerLevel * 100f:0}%");
        float bar = boiler.Pressure;
        int beats = 0;
        _bike.Engine.Chuffed += _ => beats++;
        await Ride(30f, () => To(0f, true));
        Check("flat out it chuffs away steam, and still goes", beats > 100 && boiler.Pressure < bar + 0.5f && _bike.Speed * 3.6f > 55f, $"{boiler.Pressure:0.0} bar, {_bike.Speed * 3.6f:0} km/h, tank {boiler.TankLevel * 100f:0}%");
        await Fresh(new(0f, 0.05f, 0f));
        boiler = _bike.Engine.Boiler;
        boiler.Load(boiler.Save() with { Fire = 0f, Heat = 15f });
        await Ride(3f, () => To(0f));
        Check("without steam it goes nowhere", _bike.Speed < 0.1f && _bike.Throttle > 0.9f, $"{_bike.Speed:0.0} m/s");
        Check("the fire is lit again and it makes steam", boiler.Light());
        await Ride(120f, () => Hands, () => boiler.Pressure > 6f);
        await Ride(4f, () => To(0f));
        Check("and then goes", _bike.Speed > 5f, $"{boiler.Pressure:0.0} bar, {_bike.Speed:0.0} m/s");
    }
}
