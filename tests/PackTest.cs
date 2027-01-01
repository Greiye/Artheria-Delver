using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The grid, the hall's racks, what the wheels offer from the pack, armor's protection, and that it is all kept.
// Run: godot --headless --fixed-fps 60 --path . res://tests/pack_test.tscn       With a display and -- out=<dir> it saves pictures too
public partial class PackTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private string _out;
    private ClassController Classes => _player.Classes;
    private static PackKind Kind(string id) => PackKind.Named(id);

    private void Check(string what, bool ok, string saw = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}   {saw}");
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        _out = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("out="))?[4..];
        if (_out != null) RenderingServer.RenderLoopEnabled = false;
        try { Grid(); await Hall(); await Screen(); await Protection(); await Kept(); await Bags(); await Handy(); await Tied(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Grid()
    {
        var grid = new PackGrid(4, 3);
        Check("Lies upright where it fits", grid.Lay("a", new(1, 3)) && grid.Find("a") is { Turned: false, At: { X: 0, Y: 0 } });
        Check("And turned where it only fits so", grid.Lay("b", new(1, 3)) && grid.Lay("c", new(2, 2)) && !grid.Lay("d", new(2, 2)) && grid.Lay("e", new(2, 1)));
        Check("Nothing overlaps", grid.All.All(l => grid.All.All(o => o.Id == l.Id || !o.Area.Intersects(l.Area))));
        var was = grid.Find("a").Value;
        Check("A move onto another or off the edge is refused, and changes nothing", !grid.Lay(was with { At = new(1, 0) }) && !grid.Lay(was with { At = new(0, 1) }) && grid.Find("a") == was);
        grid.Lift("b"); grid.Lift("c"); grid.Lift("e");
        Check("It may overlap its own old place", grid.Lay(was with { Turned = true }) && grid.On(new(2, 0))?.Id == "a" && grid.All.Count == 1);
    }

    private async Task Load()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(10);
    }

    // Walks up to a peg, faces it and presses the button
    private async Task At(string id)
    {
        var use = GetTree().Root.FindChild("Armory", true, false).GetNode<Interactable>($"{id}/Use");
        _player.GlobalPosition = use.GlobalPosition with { Y = 0.05f } + Vector3.Right * 0.5f;
        _player.Rotation = new(0f, Mathf.Pi / 2f, 0f);
        _player.Velocity = Vector3.Zero;
        await Frames(12);
        Input.ActionPress("interact");
        await Frames(4);
        Input.ActionRelease("interact");
        await Frames(4);
    }

    private async Task Hall()
    {
        await Load();
        _player.UseClass("Fighter");
        Check("The hall starts with a sword on a belt, and no more to choose", _player.HasPack && _player.Pack.All.Single().Id == "sword" && _player.PlaceOf("sword").Id == "hipL" && _player.Bags.Single().Id == "belt" && Classes.Carried.Single().Id == "sword", string.Join(' ', Classes.Carried.Select(i => i.Id)));
        await Shoot("armory", new(-9f, 2.1f, 2.4f), new(-12.5f, 0.8f, -2.4f));
        var sword = Classes.Carried[0];
        Classes.Hold(sword);
        await Frames(10);
        foreach (string id in new[] { "backpack", "halberd", "leather_suit", "plate_suit", "plate_helmet", "axe", "orb_sonar" })
        {
            await At(id);
            Check($"Taken from its peg: {id}", _player.Has(id));
        }
        Check("Things go outside first, and the wheel offers what is to hand", _player.PlaceOf("halberd").Id == "back" && _player.PlaceOf("axe").Id == "pack" && Classes.Carried.Select(i => i.Id).SequenceEqual(["sword", "halberd"]) && Classes.Sword.Item == sword && Classes.SwordOut);
        await Shoot("taken", new(-9f, 2.1f, 2.4f), new(-12.5f, 0.8f, -2.4f));
        await At("axe");
        Check("And put back on it", !_player.Has("axe") && Classes.Carried.Count == 2);
        await At("axe");
        _player.Discard("sword");
        Check("The one in the hand put back: it is out of the hand", Classes.Carried.Count == 1 && Classes.Sword.Item?.Id != "sword", string.Join(' ', Classes.Carried.Select(i => i.Id)));
        _player.Pocket(Kind("sword"));
        Check("And the backpack can't be left without room for what is in it", !_player.Discard("backpack") && _player.Has("backpack") && _player.PlaceOf("halberd").Id == "back");
        _player.UseClass("None");
        await Frames(5);
    }

    private async Task Press(string action) { await Tap(new InputEventAction { Action = action, Pressed = true }); await Tap(new InputEventAction { Action = action, Pressed = false }); }
    private async Task Press(JoyButton button) { await Tap(new InputEventJoypadButton { ButtonIndex = button, Pressed = true }); await Tap(new InputEventJoypadButton { ButtonIndex = button, Pressed = false }); }
    private async Task Tap(InputEvent e) { Input.ParseInputEvent(e); await Process(3); }

    private async Task Screen()
    {
        var screen = PackScreen.Open(_player);
        await Process(4);
        Check("Open, the game waits", GetTree().Paused);
        await Picture("pack");
        async Task To(string id) { var at = _player.Pack.Find(id).Value.At; for (int i = 0; i < 30 && _player.Pack.On(screen.View.Cursor)?.Id != id; i++) await Press(screen.View.Cursor.X < at.X ? "ui_right" : screen.View.Cursor.X > at.X ? "ui_left" : screen.View.Cursor.Y < at.Y ? "ui_down" : "ui_up"); }
        await To("plate_suit");
        await Press(JoyButton.Y);
        Check("Y puts armor on", _player.Suit?.Id == "plate_suit" && _player.Pack.Find("plate_suit") == null, $"{_player.Suit?.Id}");
        await To("leather_suit");
        await Press(JoyButton.Y);
        Check("Another suit swaps with it", _player.Suit?.Id == "leather_suit" && _player.Pack.Find("plate_suit") != null);
        await To("plate_suit");
        await Press(JoyButton.Y);
        await To("plate_helmet");
        await Press(JoyButton.Y);
        Check("A helmet goes with a suit", _player.Helmet?.Id == "plate_helmet" && _player.Suit?.Id == "plate_suit");
        Check("The character shows it off: near, arms out", screen.GetNode<PackFigure>("Figure").Shown > 0f);
        await Picture("shown-helmet");
        await Process(200);
        Check("And goes back to standing", screen.GetNode<PackFigure>("Figure").Shown == 0f);

        // With the mouse: the leather from its squares onto the character
        var view = screen.View;
        Vector2 from = view.Middle(_player.Pack.Find("leather_suit").Value.At), onto = view.Middle(new(-1, 2));
        async Task Mouse(Vector2 at, bool? button = null)
        {
            Input.ParseInputEvent(button is { } down ? new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at } : new InputEventMouseMotion { Position = at, GlobalPosition = at });
            await Process(2);
        }
        var figure = screen.GetNode<PackFigure>("Figure");
        await Mouse(from);
        await Mouse(from, true);
        await Mouse(from.Lerp(onto, 0.5f));
        await Mouse(onto);
        Check("Dragged over the character, a ghost of it is on them, and nothing has changed yet", figure.Ghost?.Id == "leather_suit" && _player.Suit?.Id == "plate_suit", $"{figure.Ghost?.Id}");
        await Picture("ghost");
        await Mouse(onto, false);
        Check("Dropped, it is on, and the character shows it", _player.Suit?.Id == "leather_suit" && figure.Shown > 0f && figure.Ghost == null, $"{_player.Suit?.Id}");
        await Process(25);
        await Picture("shown-suit");
        from = view.Middle(_player.Pack.Find("sword").Value.At);
        await Mouse(from);
        await Mouse(from, true);
        await Mouse(onto);
        await Mouse(onto, false);
        Check("A sword dropped on them goes back to its squares", view.Lifted == null && _player.Pack.Find("sword") != null);
        await Mouse(view.Middle(_player.Pack.Find("plate_suit").Value.At));
        await Press(JoyButton.Y);
        await To("sword");
        var was = _player.Pack.Find("sword").Value;
        await Press("ui_accept");
        await Press(JoyButton.X);
        await Press("ui_cancel");
        Check("Let go, it is where it was", screen.View.Lifted == null && _player.Pack.Find("sword") == was && IsInstanceValid(screen));
        await Press("ui_accept");
        await Press(JoyButton.X);
        var long_ = _player.Pack.Find("sword").Value.Size;
        var corner = (from y in Enumerable.Range(0, 5).Reverse() from x in Enumerable.Range(0, 4).Reverse() where _player.Fits(new("sword", new(x, y), long_, true)) select new Vector2I(x, y)).First();
        for (int i = 0; i < 20 && screen.View.Cursor != corner; i++) await Press(screen.View.Cursor.Y > corner.Y ? "ui_up" : screen.View.Cursor.X > corner.X ? "ui_left" : screen.View.Cursor.X < corner.X ? "ui_right" : "ui_down");
        await Picture("lifted");
        await Press("ui_accept");
        Check("Turned and laid inside the pack", _player.Pack.Find("sword") is { Turned: true } laid && laid.At == corner, $"{_player.Pack.Find("sword")}");
        await Picture("worn-screen");
        await Press("ui_cancel");
        await Process(4);
        Check("Closed, it goes on", !IsInstanceValid(screen) && !GetTree().Paused);
        await Shoot("worn", _player.GlobalPosition + new Vector3(1.7f, 1.4f, -1.6f), _player.GlobalPosition + Vector3.Up * 0.95f, true);
    }

    private async Task Protection()
    {
        float Lost(params BodyZone[] on)
        {
            var self = Classes.Self;
            self.Restore();
            self.Take(new HitInfo { Direction = Vector3.Forward, Damage = 20f, On = on, NeverKills = true });
            return 100f - self.Health;
        }
        _player.PutOn(Kind("plate_suit"));
        _player.Discard("leather_suit");        // room to take the plate off
        await Frames(2);
        float body = Lost(BodyZone.Torso), leg = Lost(BodyZone.LeftLeg), head = Lost(BodyZone.Head), burden = _player.Motor.CadenceScale;
        _player.TakeOff(Kind("plate_helmet"));
        float open = Lost(BodyZone.Head);
        _player.TakeOff(Kind("plate_suit"));
        float bare = Lost(BodyZone.Torso), bareLeg = Lost(BodyZone.LeftLeg), bareHead = Lost(BodyZone.Head);
        Check("Plate stops 45% on the body and the legs", Mathf.Abs(body - bare * 0.55f) <= 0.51f && Mathf.Abs(leg - bareLeg * 0.55f) <= 0.51f && bare > 10f, $"body {bare} to {body}, leg {bareLeg} to {leg}");
        Check("The helmet stops half on the head, and the suit nothing there", Mathf.Abs(head - bareHead * 0.5f) <= 0.51f && open == bareHead, $"head {bareHead} to {head}");
        Check("Plate slows climbs and rolls, and off it is gone", burden == 1.15f && _player.Motor.CadenceScale == 1f && _player.Motor.StaminaUse == 1f);
        Check("Its pieces are off the body too", !_player.Weapons.Skeleton.GetChildren().Any(c => c.Name.ToString().StartsWith("Plate_")));
        _player.Discard("plate_suit");
        _player.Pocket(Kind("leather_suit"));
        _player.PutOn(Kind("leather_suit"));
        Classes.Self.Restore();
    }

    private async Task Kept()
    {
        var was = _player.Pack.All.OrderBy(l => l.Id).ToArray();
        _player.GetParent().QueueFree();
        await Frames(3);
        await Load();
        Check("The next visit has the same things in the same places", _player.Pack.All.OrderBy(l => l.Id).SequenceEqual(was) && _player.Suit?.Id == "leather_suit", $"{_player.Pack.All.Count} of {was.Length}");
        Check("And wears them", Classes.Self.Worn.Single().Id == "leather_suit" && _player.Weapons.Skeleton.GetChildren().Any(c => c.Name.ToString().StartsWith("Plate_")));
        var orbs = _player.Pack.Find("orb_sonar");
        _player.UseClass("None");
        Input.ActionPress("grapple_throw");
        await Frames(25);
        if (!_player.Wheel.Items.Any(i => i?.Id == "orb_sonar")) { Input.ActionPress(DemoPlayer.WheelPageAction); await Frames(2); Input.ActionRelease(DemoPlayer.WheelPageAction); await Frames(2); }
        Check("The items page has the orb that was taken, and not the other", orbs != null && _player.Wheel.Items.Any(i => i?.Id == "orb_sonar") && !_player.Wheel.Items.Any(i => i?.Id == "orb_lidar"));
        Input.ActionRelease("grapple_throw");
        await Frames(3);
    }

    private async Task Bags()
    {
        foreach (string id in _player.Pack.All.Select(l => l.Id).ToArray()) _player.Discard(id);
        _player.Discard("backpack");
        _player.Discard("belt");
        Check("With no bag there are the pockets, and no sword goes in them", _player.Places.Single().Id == "pockets" && !_player.Pocket(Kind("sword")) && _player.Pocket(Kind("knife")));
        Check("A thigh pouch takes small things", _player.Pocket(Kind("thigh_pouch")) && _player.Places.Count() == 2);
        _player.Pocket(Kind("light_pack"));
        Check("A light pack takes one long thing across it", _player.Pocket(Kind("sword")) && _player.PlaceOf("sword").Id == "back");
        _player.Pocket(Kind("backpack"));
        Check("A backpack instead of it keeps what was there", !_player.Has("light_pack") && _player.PlaceOf("sword").Id == "back" && _player.Places.Count() == 6, string.Join(' ', _player.Places.Select(p => p.Id)));
        _player.Pocket(Kind("belt"));
        _player.Pocket(Kind("mace"));
        _player.Pocket(Kind("orb_lidar"));
        await Frames(5);
        var gear = _player.Weapons.Skeleton.GetChildren().Where(c => c.Name.ToString().StartsWith("Gear_")).Select(c => c.Name.ToString()[5..]).ToArray();
        Check("Bags and what hangs outside are on the body, and not what is stowed", new[] { "backpack", "belt", "thigh_pouch", "sword", "mace" }.All(gear.Contains) && !gear.Contains("knife"), string.Join(' ', gear));
        await Shoot("gear-back", _player.GlobalPosition + new Vector3(-1.9f, 1.4f, 0.7f), _player.GlobalPosition + Vector3.Up * 0.95f, true);
        await Shoot("gear-front", _player.GlobalPosition + new Vector3(1.7f, 1.3f, -1f), _player.GlobalPosition + Vector3.Up * 0.95f, true);
        var screen = PackScreen.Open(_player);
        await Process(6);
        await Picture("bags-screen");
        await Press("ui_cancel");
        await Process(4);
    }

    // To hand: its own button, a tidy, and the numbers beside those of what is held
    private async Task Handy()
    {
        foreach (string id in new[] { "nunchaku", "hammer", "whip" }) _player.Pocket(Kind(id));
        // Scattered through the backpack's inside, with gaps between
        _player.Move(new("knife", new(5, 4), Kind("knife").Size, false));
        _player.Move(new("hammer", new(3, 1), Kind("hammer").Size, false));
        var outside = _player.Pack.All.Where(l => _player.PlaceAt(l.At).Slot).ToArray();
        string[] had = [.. _player.Pack.All.Select(l => l.Id).Order()];
        _player.Tidy();
        var loose = _player.Pack.All.Where(l => !_player.PlaceAt(l.At).Slot).ToArray();
        bool apart = loose.All(a => loose.All(b => a.Id == b.Id || !a.Area.Intersects(b.Area)));
        Check("Tidied, everything is still there, nothing overlaps, and what hangs outside hasn't moved", had.SequenceEqual(_player.Pack.All.Select(l => l.Id).Order()) && apart && outside.All(o => _player.Pack.Find(o.Id) == o),
            string.Join(' ', _player.Pack.All.Select(l => $"{l.Id}@{l.At}")));
        Check("With the largest first", _player.Pack.Find("hammer").Value.At is var big && _player.Pack.Find("knife").Value.At is var small && (big.Y < small.Y || (big.Y == small.Y && big.X < small.X)), $"hammer {_player.Pack.Find("hammer")?.At}, knife {_player.Pack.Find("knife")?.At}");
        Classes.Hold(Classes.Carried.Find(i => i.Id == "sword"));
        await Frames(5);
        string mace = _player.Compared(Kind("mace")), sword = _player.Compared(Kind("sword"));
        Check("A weapon's reach is told beside that of the one in the hand", mace.StartsWith("Reach") && mace.Contains("blunt") && mace.Contains("In your hand: sword") && sword.EndsWith("In your hand"), $"{mace} | {sword}");
        Check("Nets, smoke and health kits are counted there", _player.Supplies.Contains("Nets") && _player.Supplies.Contains("Smoke grenades") && _player.Supplies.Contains("Health kits"), _player.Supplies);

        // The pad's button for starting over, held
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = true });
        await Frames(Mathf.CeilToInt(DemoPlayer.HoldForPack * 60f) + 8);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = false });
        await Process(4);
        var open = GetTree().Root.GetNodeOrNull<PackScreen>("PackScreen");
        Check("Held, the start-over button opens the pack", open != null && GetTree().Paused);
        await Picture("pack-tidy");
        await Press(JoyButton.RightShoulder);
        Check("RB tidies from there", open != null && had.SequenceEqual(_player.Pack.All.Select(l => l.Id).Order()));
        await Press("ui_cancel");
        await Process(6);
        Check("And B closes it", GetTree().Root.GetNodeOrNull<PackScreen>("PackScreen") == null && !GetTree().Paused);
    }

    private async Task Tied()
    {
        _player.UseClass("Fighter");
        _player.Discard("sword");
        _player.Discard("mace");
        _player.Pocket(Kind("roped"));
        await Frames(5);
        var rope = Classes.Carried.First(i => i.Id == "roped");
        Classes.Hold(rope);
        await Frames(30);
        LooseWeapon.Drops.Real = true;
        int Loose() => GetTree().Root.FindChildren("*", "", true, false).OfType<LooseWeapon>().Count();
        int before = Loose();
        ClassController.KnockLoose(Classes.Self);
        await Frames(20);
        Check("Knocked out of the hand, the roped sword is hauled, not dropped", !Classes.SwordOut && Loose() == before && _player.SwordArms.Hauling, $"{Loose() - before} loose");
        if (_out != null)
        {
            var side = _player.GlobalTransform * new Vector3(0.3f, 1.5f, -3.2f);
            await Shoot("hauled", side, _player.GlobalPosition + Vector3.Up * 0.8f, true);
        }
        await Frames((int)(ClassController.ReelTime * 60f) + 30);
        Check("And is back, the same one", !_player.SwordArms.Hauling && Classes.Sword.Item == rope && Classes.Carried.Contains(rope));
        LooseWeapon.Drops.Real = false;
    }

    // From a camera of its own, without what is drawn over the game
    private async Task Shoot(string name, Vector3 from, Vector3 at, bool human = false)
    {
        if (_out == null) return;
        var camera = new Camera3D { Fov = 55f };
        AddChild(camera);
        camera.LookAtFromPosition(from, at);
        bool dog = _player.PlayAsDog;
        if (human) { _player.PlayAsDog = false; _player.Dress(); }
        var layers = GetTree().Root.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>().Where(l => l.Visible).ToArray();
        var stations = GetTree().Root.FindChild("Armory", true, false).GetParent<Node3D>();
        stations.SetProcess(false);     // it hides itself with the HUD
        foreach (var layer in layers) layer.Visible = false;
        camera.MakeCurrent();
        await Picture(name);
        foreach (var layer in layers) layer.Visible = true;
        stations.SetProcess(true);
        _player.PlayAsDog = dog;
        _player.Dress();
        _player.Camera.Camera.MakeCurrent();
        camera.QueueFree();
    }

    private async Task Picture(string name)
    {
        if (_out == null) return;
        // Only what is saved is drawn. Needs --fixed-fps, and must go if the game gets GPU particles
        RenderingServer.RenderLoopEnabled = true;
        await Process(6);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
        RenderingServer.RenderLoopEnabled = false;
    }

    private async Task Process(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}
