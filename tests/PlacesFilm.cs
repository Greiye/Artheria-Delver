using System;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// A walk through the places to listen to, with --write-movie. Nothing here sets a sound off but what the player does, so it runs on older builds too:
// tools/sounds/film.sh <out.mp4>
public partial class PlacesFilm : OpenWorldProbe
{
    private Label _says;
    private void Say(string text) => _says.Text = text;

    private async Task Put(float x, float z, float yaw, float y = 0.1f)
    {
        Loose();
        Player.GoTo(World.At(x, y, z), yaw, 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(5);
    }
    private async Task Roll(float seconds, Action each = null) { for (int i = 0; i < seconds * 60f; i++) { each?.Invoke(); await Frames(1); } }
    private Task Walk(float seconds, float x, float z) => Roll(seconds, () => { if (new Vector2(Me.X - x, Me.Z - z).Length() > 1f) Steer(new(x, 0f, z), false, 0.6f); else Loose(); });

    protected override async Task Run()
    {
        GetViewport().Scaling3DScale = 0.5f;
        foreach (var layer in Map.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
        var over = new CanvasLayer { Layer = 90 };
        AddChild(over);
        over.AddChild(_says = new Label { Position = new(20f, 14f) });
        _says.AddThemeFontSizeOverride("font_size", 26);
        _says.AddThemeConstantOverride("outline_size", 8);
        _says.AddThemeColorOverride("font_outline_color", Colors.Black);
        World.Journal.Visible = false;
        GD.Print($"FILM {Engine.GetProcessFrames()}");

        Say("Town, market time");
        await Put(96f, 122f, 0f);
        await Walk(11f, 95f, 103f);
        Say("Town: somebody speaks");
        SpokenLines.Say(World, "coffeekeeper", "Welcome to the Long Way Up. You look like you took it.");
        await Walk(6f, 95f, 99f);
        Say("Out in the country, by day");
        await Put(60f, 205f, 0.4f);
        await Walk(15f, 52f, 190f);
        Say("Down to the river");
        await Put(112f, 226f, -Mathf.Pi * 0.5f);
        await Walk(8f, 126f, 226f);
        Say("A campfire at dusk");
        var fire = CampProps.Campfire();
        World.AddChild(fire);
        fire.GlobalPosition = World.At(52f, 0f, 186f);
        World.Segment = Segment.Dusk;
        await Put(52f, 194f, 0f);
        await Walk(14f, 52.3f, 188.6f);
        Say("A fight");
        var foe = new CombatDummy { Position = World.At(56f, 0f, 190f), Mode = DummyMode.Idle };
        Map.AddChild(foe);
        Player.Enemies = true;
        Player.UseClass("Fighter");
        await Put(56f, 191.1f, 0f);
        await Tap("shared_lock");
        for (int i = 0; i < 9; i++) { await Tap("fighter_light"); await Roll(0.75f); }
        Player.Classes.StandDown();
        foe.QueueFree();
        Player.UseClass("None");
        Player.Enemies = false;
        Say("After the fight, night");
        World.Segment = Segment.Night;
        await Walk(12f, 52.3f, 188.6f);
        Say("Under the temple");
        Chapter1.Open(Player, 3);
        await Roll(11f);
        GD.Print($"FILM {Engine.GetProcessFrames()}");
    }
}
