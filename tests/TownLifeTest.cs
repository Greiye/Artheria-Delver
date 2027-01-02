using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// People about town: who is there in which segment, that nobody comes or goes in sight, that they make room and that they run.
public partial class TownLifeTest : OpenWorldProbe
{
    private readonly Dictionary<Townsfolk, (Vector3 At, bool Hid)> _was = new();
    private int _popped, _most;
    private bool _watch;
    private string _who = "";

    // Anyone who comes, goes or jumps in the picture
    public override void _PhysicsProcess(double delta)
    {
        if (World?.Town == null) return;
        _most = Mathf.Max(_most, World.Town.About.Count());
        foreach (var person in World.Town.People)
        {
            var body = person.Body;
            Vector3 now = body.GlobalPosition;
            if (_watch && _was.TryGetValue(body, out var was) && was.At.DistanceTo(now) > 0.6f)
                if ((was.At.Y > -5f && !was.Hid) || (now.Y > -5f && !World.Town.Unseen(now))) { _popped++; _who = $"{person.Spot?.Name} {Local(was.At)} -> {Local(now)}"; }
            _was[body] = (now, now.Y < -5f || (_watch && World.Town.Unseen(now)));
        }
    }

    private int InMarket => World.Town.About.Count(p => { var at = Local(p.Body.Place); return at.X is > 78f and < 114f && at.Z is > 78f and < 113f; });

    protected override async Task Run()
    {
        var town = World.Town;
        await Frames(30);
        Check("never more than 24", town.People.Count == TownLife.Most && town.About.Count() <= 24);
        Check("a market in the market segment", InMarket >= 14, $"{InMarket} in the square, {town.About.Count()} about");
        var doing = town.About.Where(p => p.Spot != null).Select(p => p.Body.Does).ToHashSet();
        Check("they stand, talk, browse and sit", new[] { "stand", "talk", "browse", "sit" }.All(doing.Contains), string.Join(" ", doing));
        Check("everyone at a spot of this segment", town.About.All(p => p.Spot == null || p.Spot.Used.Contains(Segment.Market)));
        Check("each is one mesh without a shadow of the sun", town.People.All(p => p.Body.FindChildren("*", "MeshInstance3D", true, false).Count == 1 && p.Body.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().All(m => m.Mesh.GetSurfaceCount() == 1 && m.CastShadow == GeometryInstance3D.ShadowCastingSetting.Off)) && town.HasNode("Blobs"));
        Check("their animation is the sparse kind", town.People.All(p => p.Body.GetChildren().OfType<SceneTuning.SparseAnimation>().Any()));

        // The segments, looked at from the middle of the square
        Player.GoTo(World.At(96f, 0.1f, 104f), 0f, 8);
        await Frames(90);
        _was.Clear();
        _watch = true;
        int market = InMarket;
        Player.Familiarity.SetLevel(ParkourWeapons.WeaponFamiliarity.Knife, 1f);
        World.Segment = Segment.Night;
        float faded = Player.Familiarity.Level(ParkourWeapons.WeaponFamiliarity.Knife);
        Check("two segments on, unused weapons have faded by two", Mathf.Abs(faded - 0.99875f) < 0.0001f, $"{faded:0.00000}");
        await Until(() => InMarket <= 3, 60f);
        Check("at night the square empties", InMarket <= 3, $"{market} -> {InMarket}");
        Check("and nobody vanished in sight", _popped == 0, $"{_popped} {_who}");
        World.Segment = Segment.Morning;
        World.Segment = Segment.Market;
        await Until(() => InMarket >= 14, 60f);
        Check("they come back for the market", InMarket >= 14, $"{InMarket}");
        Check("and nobody appeared in sight", _popped == 0, $"{_popped} {_who}");
        // Turning round and walking about
        for (int i = 0; i < 360; i++) { Player.RotateY(Mathf.Tau / 180f); await Frames(1); }
        await GoBy([new(96f, 0f, 70f), new(96f, 0f, 96f), new(70f, 0f, 96f), new(96f, 0f, 96f), new(96f, 0f, 150f)], true, 2f, 30f);
        Check("nor while one runs about town", _popped == 0, $"{_popped} {_who}");
        _watch = false;

        // Making room
        Player.GoTo(World.At(96f, 0.1f, 150f), 0f, 8);
        await Frames(30);
        var one = town.About.First(p => p.Spot != null);
        one.Body.Into(World.At(96f, 0f, 140f), Vector3.Forward, "stand", 0f);
        one.Spot = town.People.Select(p => p.Spot).First(s => s?.Does == "stand") ?? one.Spot;
        float nearest = 9f;
        await GoBy([new(96f, 0f, 134f)], true, 1f, 10f, () => nearest = Mathf.Min(nearest, one.Body.GlobalPosition.DistanceTo(Player.GlobalPosition)));
        Check("steps aside for the player", nearest is > 0.6f and < 4f, $"{nearest:0.00} m");

        // Bloody or muddy, whoever is on their feet steps back
        one.Body.Into(World.At(96f, 0f, 140f), Vector3.Forward, "stand", 0f);
        Player.GoTo(World.At(96f, 0.1f, 141.4f), 0f, 8);
        await Frames(40);
        float clean = one.Body.Place.DistanceTo(Player.GlobalPosition);
        town.Shunned = () => true;
        await Frames(150);
        float filthy = one.Body.Place.DistanceTo(Player.GlobalPosition);
        town.Shunned = () => Player.Filthy;
        Check("from someone bloody or muddy they step back", clean < 2f && filthy > clean + 1f && !one.Flees, $"{clean:0.00} -> {filthy:0.00} m");
        await Frames(120);
        Check("and back", one.Body.Aside.Length() < 0.1f || one.Body.Walking);
        World.Horse.GlobalPosition = World.At(96f, 0.05f, 172f);
        World.Horse.Rotation = Vector3.Zero;
        Player.GetOn(World.Horse);
        one.Body.Into(World.At(96f, 0f, 146f), Vector3.Back, "stand", 0f);
        nearest = 9f;
        float slowest = 99f;
        await GoBy([new(96f, 0f, 138f)], true, 2f, 10f, () => { nearest = Mathf.Min(nearest, one.Body.GlobalPosition.DistanceTo(World.Horse.GlobalPosition)); if (Me.Z is < 154f and > 140f) slowest = Mathf.Min(slowest, World.Horse.Speed); });
        Check("and for a horse at a gallop", nearest is > 0.8f and < 6f && slowest > 7f, $"{nearest:0.00} m, horse not under {slowest:0.0} m/s");
        Player.ThrowOff();

        // A fight at the edge of town, where there is one: three people are brought near it
        World.Horse.GlobalPosition = World.At(103f, 0.05f, 146f);      // it runs on by itself, and would stand between the two
        Player.GoTo(World.At(96f, 0.1f, 158f), 0f, 8);
        await Frames(90);
        var close = town.About.Where(p => p.Spot != null).Take(3).ToArray();
        for (int i = 0; i < close.Length; i++) close[i].Body.Into(World.At(93f + 3f * i, 0f, 149f), Vector3.Back, "stand", 0f);
        Player.UseClass("Fighter");
        var foe = Player.MakeFoe("Brawler", World.At(96f, 0.1f, 162f), new ParkourClasses.EnemySquad(Player.FoeTuning) { Spares = Player.OffLimits }, 0f);
        await Until(() => foe.Brain?.Fighting ?? false, 6f);
        await Until(() => close.Any(p => p.Flees), 3f);
        Check("a fight sets them running", close.Length > 2 && close.Count(p => p.Flees) >= close.Length - 1, $"{close.Count(p => p.Flees)} of {close.Length}, foe {foe.Brain?.Doing} {foe.Brain?.Fighting} {foe.Combatant.IsAlive} at {Local(foe.GlobalPosition)}, me {Me}, seen {foe.Classes.Striker.CanSee(Player.Classes.Self)} {string.Join(",", foe.Classes.Foes(10f).Select(f => f.Name))}");
        await Frames(300);
        int near = town.About.Count(p => p.Body.Place.DistanceTo(foe.GlobalPosition) < TownLife.FleesFrom && !p.Body.Walking);
        Check("clear of it", near == 0, $"{near} still within 15 m");
        foe.QueueFree();
        await Until(() => town.About.All(p => !p.Flees), 12f);
        Check("and back when it is over", town.About.All(p => !p.Flees));
        Check("never more than 24 the whole time", _most <= 24, $"{_most}");
    }
}
