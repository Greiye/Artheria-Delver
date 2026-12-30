using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourWeapons;
using Swimming;

// Swimming by itself: where there is water, how one moves in it, breath, and what weapons do down there
public partial class SwimmingTest : UnderwaterProbe
{
    protected override async Task Run()
    {
        Numbers();
        await Moves();
        await Breathing();
        await Fighting();
        await Looks();
    }

    private void Numbers()
    {
        var box = new WaterBox(new(new(0f, -3f, 0f), new(2f, 4f, 2f)), 0f, Vector3.Right);
        Check("A box is wet up to its surface", box.At(new(1f, -0.1f, 1f)) is { Surface: 0f } at && at.Flow == Vector3.Right && box.At(new(1f, 0.1f, 1f)) == null && box.At(new(3f, -1f, 1f)) == null);
        System.Func<Vector3, WaterSample?> source = box.At;
        Waters.Add(source);
        Waters.Add(source);
        bool there = Waters.At(new(1f, -1f, 1f)) != null;
        Waters.Remove(source);
        Check("A source counts once, and is gone when removed", there && Waters.At(new(1f, -1f, 1f)) == null);
        var breath = new Breath();
        float hurt = 0f;
        for (int i = 0; i < 44 * 60; i++) hurt += breath.Tick(1f / 60f, true, false);
        bool holds = hurt == 0f && !breath.IsOut;
        for (int i = 0; i < 3 * 60; i++) hurt += breath.Tick(1f / 60f, true, false);
        Check("Breath lasts 45 seconds, then takes 10 health a second", holds && hurt is > 15f and < 25f, $"{hurt:0.0}");
        for (int i = 0; i < 125; i++) breath.Tick(1f / 60f, false, false);
        Check("Two seconds of air fill the lungs", breath.Left == 1f);
        for (int i = 0; i < 20 * 60; i++) breath.Tick(1f / 60f, true, true);
        Check("Hard work uses air twice as fast", Mathf.Abs(breath.SecondsLeft - 5f) < 0.2f, $"{breath.SecondsLeft:0.0}");
    }

    private async Task Moves()
    {
        await Put(SunkenTemple.Start);
        Check("Dry on the landing", Player.IsOnFloor() && Self is { Wading: 1f, Swims: false, Submerged: false }, $"{Me}");
        await Put(new(0f, -1.6f, 0f));
        await Frames(150);
        Check("Left alone one floats with the head out", Player.IsSwimming && Me.Y is > -1.5f and < -1.2f && !Self.Submerged && Player.WipClip == "swim_idle", $"{Me.Y:0.00}, {Player.WipClip}");

        await Put(new(0f, -4f, 0f));
        float from = Me.Y;
        await Frames(120);
        Check("Below one sinks slowly", from - Me.Y is > 0.2f and < 0.5f, $"{from - Me.Y:0.00} m in 2 s");
        // Out in front, down and up, each to where one looks
        foreach (var (name, to) in new[] { ("ahead", new Vector3(0f, -3f, 7f)), ("down", new Vector3(0f, -6.2f, 3f)), ("up", new Vector3(0f, -1.6f, 6f)) })
        {
            await Put(new(0f, -4f, -2f));
            Check($"Swims where one looks, {name}", await SwimTo(to, 0.7f, false, 8f), $"{Me}");
        }
        await Put(new(0f, -4f, -4.5f));
        Look(new(0f, -3.05f, 9f));
        Hold("forward", true);
        await Frames(90);
        float stroke = Player.Velocity.Length();
        string clip = Player.WipClip;
        Hold("sprint", true);
        await Frames(60);
        float kick = Player.Velocity.Length();
        Check("A stroke is 2.2 m/s and a hard kick 3.5", Mathf.Abs(stroke - 2.2f * Player.Motor.Row.MoveSpeed) < 0.1f && Mathf.Abs(kick - 3.5f * Player.Motor.Row.MoveSpeed) < 0.15f && clip == "swim" && Player.WipClip == "swim_under", $"{stroke:0.00}, {kick:0.00}, {clip}, {Player.WipClip}");
        Loose();
        await Put(new(0f, -4f, 0f));
        Hold("jump", true);
        await Frames(60);
        float up = Me.Y + 4f;
        await Put(new(0f, -4f, 0f));
        Hold("slide", true);
        await Frames(60);
        Check("Jump goes up and crouch goes down", up > 1.2f && Me.Y < -5.2f, $"{up:0.0}, {Me.Y + 4f:0.0}");
        await Put(new(0f, -4f, 0f));
        float air = Player.Air.Left;
        Hold("right", true); Hold("roll", true);
        await Frames(20);
        Check("Roll darts aside for some breath", Mathf.Abs(Me.X) > 0.9f && Player.Air.Left < air - 0.03f, $"{Me.X:0.0} m, breath {Player.Air.Left:0.00}");

        // Out over the edge, whatever one can do
        foreach (int rating in new[] { 1, 8 })
        {
            await Put(new(2f, -1.3f, -4f), 0f);
            Player.Motor.Agility.Rating = rating;
            int slips = 0;
            void Slip() => slips++;
            Player.Motor.LedgeSlipped += Slip;
            Hold("forward", true); Hold("jump", true);
            bool dry = await Until(() => Me is { Y: > 0.45f, Z: < -6f } && Player.IsOnFloor(), 7f);
            Loose();
            await Frames(40);
            Player.Motor.LedgeSlipped -= Slip;
            Check($"Climbs out over the edge, agility {rating}", dry && slips == 0 && Player.WipClip == null && !Player.IsSwimming && Self.Wading == 1f, $"{Me}, {Player.WipClip}");
        }
    }

    private async Task Breathing()
    {
        await Put(new(0f, -5f, 23f));
        Check("In the pocket under the tunnel's roof there is a surface", Self.Submerged && WaterWatch.Under(Player.GlobalPosition) is { Surface: SunkenTemple.PocketAt });
        Player.Air.Spend(100f);
        Hold("jump", true);
        await Until(() => !Self.Submerged, 3f);
        Hold("jump", false);
        await Frames(150);
        Check("and air to breathe", Player.Air.Left == 1f && !Self.Submerged, $"{Player.Air.Left:0.00} at {Me}");
        await Put(new(0f, -6f, 15f));
        Player.Air.Spend(100f);
        float health = Self.Health;
        await Frames(120);
        Check("Out of breath it hurts, and doesn't kill at once", health - Self.Health is > 10f and < 30f && Self.IsAlive, $"{health - Self.Health:0}");
        await Put(SunkenTemple.Start);
        await Frames(5);
        Check("Coming to again fills the lungs", Player.Air.Left == 1f && Self.Health == Self.MaxHealth);
    }

    private async Task Fighting()
    {
        await Put(new(0f, -5f, 0f));
        var foe = new CharacterBody3D { Position = Temple.Position + new Vector3(0f, -5f, 1.2f) };
        var other = new Combatant { Team = 1 };
        foe.AddChild(other);
        AddChild(foe);
        await Frames(3);
        float Hurt(HitInfo hit) { other.Health = 100f; other.Take(hit with { Source = Self, Direction = Vector3.Back, Damage = 20f }); return 100f - other.Health; }
        float thrust = Hurt(new() { Cuts = true }), slash = Hurt(new() { Cuts = true, Along = Vector3.Right }), punch = Hurt(new());
        Check("Under water a thrust counts full, a slash and a punch half", thrust == 20f && slash == 10f && punch == 10f, $"{thrust}, {slash}, {punch}");
        Check("Fire goes out", Hurt(new() { Burn = 2f }) == 0f && other.Burning == 0f);
        foe.Free();
        Player.Weapons.Draw(Weapon.Pistol);
        await Frames(5);
        Check("Powder doesn't burn", Player.Weapons.Drowned);
        Player.Weapons.Draw(Weapon.None);
        await Put(SunkenTemple.Start);
        await Frames(3);
        Check("and does again on land", !Player.Weapons.Drowned);
    }

    private async Task Looks()
    {
        var camera = Player.Camera.Camera;
        var dry = camera.Environment;
        await Put(new(0f, -5f, 2f));
        await Frames(40);
        int bus = AudioServer.GetBusIndex("Movement");
        bool dull = Enumerable.Range(0, AudioServer.GetBusEffectCount(bus)).Any(i => AudioServer.GetBusEffect(bus, i) is AudioEffectLowPassFilter && AudioServer.IsBusEffectEnabled(bus, i));
        Check("The camera under water gets fog, a tint and dull sound", Player.Under.IsUnder && camera.Environment != dry && camera.Environment.FogEnabled && dull);
        await Put(SunkenTemple.Start);
        await Frames(40);
        bool clear = !Enumerable.Range(0, AudioServer.GetBusEffectCount(bus)).Any(i => AudioServer.GetBusEffect(bus, i) is AudioEffectLowPassFilter && AudioServer.IsBusEffectEnabled(bus, i));
        Check("and gives it all back above", !Player.Under.IsUnder && camera.Environment == dry && clear);
    }
}
