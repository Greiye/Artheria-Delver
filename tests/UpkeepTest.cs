using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Wear on edges and armor, hunger once a week, and what blood and dirt do with people. None of it may press.
// Run: godot --headless --fixed-fps 60 --path . res://tests/upkeep_test.tscn
public partial class UpkeepTest : Node
{
    private int _failures;
    private DemoPlayer _player;
    private Combatant Self => _player.Classes.Self;

    private void Check(string what, bool ok, string saw = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}   {saw}");
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Run()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        await Frames(5);

        // Wear
        var wear = _player.Wear;
        string told = "";
        wear.Low += id => told += id + " ";
        Check("The player's things can wear, and start as new", Self.Wear == wear && wear.Of("sword") == 1f && wear.Edge("sword") == 1f && !wear.Any);
        for (int i = 0; i < 100; i++) wear.Use("sword", Wear.PerCut);
        Check("A hundred cuts take four tenths off an edge, and eight in a hundred off its damage", Mathf.Abs(wear.Of("sword") - 0.6f) < 0.001f && Mathf.Abs(wear.Edge("sword") - 0.92f) < 0.001f && wear.Any, $"{wear.Of("sword")}, {wear.Edge("sword")}");
        for (int i = 0; i < 400; i++) wear.Use("sword", Wear.PerCut);
        Check("At its worst it still does eight tenths, and its owner was told once", wear.Of("sword") == 0f && wear.Edge("sword") == Wear.Dull && told == "sword ", $"{wear.Edge("sword")}, '{told}'");
        Check("Armor at its worst still stops three quarters of what it did", Mathf.Abs(wear.Through("plate", 0.55f) - 0.55f) < 0.001f, $"{wear.Through("plate", 0.55f)}");
        wear.Use("plate", 1f);
        Check("Worn through, plate lets 66% by instead of 55%", Mathf.Abs(wear.Through("plate", 0.55f) - 0.6625f) < 0.001f, $"{wear.Through("plate", 0.55f)}");
        Wear.On = false;
        Check("Switched off, everything is as new", wear.Of("sword") == 1f && wear.Through("plate", 0.55f) == 0.55f && !wear.Any);
        Wear.On = true;

        // Blows on what is worn
        wear.Mend();
        Self.Worn = Armor.All.Where(a => a.Id is "plate_suit" or "plate_helmet").ToArray();
        for (int i = 0; i < 5; i++) { Self.Restore(); Self.Take(new HitInfo { Damage = 10f, Direction = Vector3.Back, On = [BodyZone.Torso], Unblockable = true, NeverKills = true }); }
        Check("A blow to the body wears the suit and not the helmet", Mathf.Abs(wear.Of("plate_suit") - (1f - 5f * Wear.PerBlow)) < 0.001f && wear.Of("plate_helmet") == 1f, $"{wear.Of("plate_suit")}, {wear.Of("plate_helmet")}");
        Self.Worn = [];
        Self.Restore();

        // The grindstone in the yard
        var stone = Interactable.All.SingleOrDefault(i => i.Called == "Grindstone");
        Check("The armory has a grindstone", stone != null && stone.Prompt().Contains("Hone"), stone?.Prompt());
        stone?.Act();
        Check("It puts everything right", !wear.Any && wear.Of("plate_suit") == 1f && stone.Prompt().Contains("Nothing"), stone?.Prompt());

        // Hunger
        for (int i = 0; i < DemoPlayer.Week - 1; i++) _player.PassSegment();
        Check("Six days and three parts on, not hungry", !_player.Hungry && Self.Fed == 1f, $"{_player.SinceMeal}");
        _player.PassSegment();
        Check("After a week, hungry: stamina comes back a tenth slower, and nothing else", _player.Hungry && Self.Fed == DemoPlayer.HungryBreath && Self.Health == Self.MaxHealth, $"{Self.Fed}");
        for (int i = 0; i < 200; i++) _player.PassSegment();
        Check("It never gets worse than that", Self.Fed == DemoPlayer.HungryBreath && Self.IsAlive, $"{Self.Fed}");
        _player.Eat();
        Check("Eating ends it for another week", !_player.Hungry && Self.Fed == 1f && _player.SinceMeal == 0);
        DemoPlayer.GetsHungry = false;
        for (int i = 0; i < 40; i++) _player.PassSegment();
        Check("Switched off, never hungry", !_player.Hungry && Self.Fed == 1f);
        DemoPlayer.GetsHungry = true;
        _player.Eat();

        // Blood and dirt
        await Frames(20);
        var marks = _player.FindChildren("*", "", true, false).OfType<WoundMarks>().First(m => m.Fighter == Self);
        Check("Clean, people take the player as they are", _player.Filth < 0.1f && !_player.Filthy && _player.Presence == 0, $"{_player.Filth}");
        for (int i = 0; i < 40; i++) marks.Muddy(_player.GlobalPosition.Y, 1f, 2f);
        await Frames(2);
        Check("Muddy all over, Charisma counts for two less", _player.Filthy && _player.Presence == DemoPlayer.FilthyCharisma, $"{_player.Filth}");
        Check("Which costs a tier at the haggle", Chapter1Rules.Haggle(10) == Chapter1Rules.Tier.Pass && Chapter1Rules.Haggle(10 + _player.Presence) == Chapter1Rules.Tier.Fail && ParleyRules.HirePrice(100, 10 + _player.Presence) > ParleyRules.HirePrice(100, 10));
        DemoPlayer.GrimeCounts = false;
        Check("Unless that is switched off", !_player.Filthy && _player.Presence == 0);
        DemoPlayer.GrimeCounts = true;
        marks.Clean();
        await Frames(2);
        Check("Washed, it is over", !_player.Filthy && _player.Presence == 0, $"{_player.Filth}");

        // The new rows are in the options
        var menu = map.GetNode<PauseMenu>("PauseMenu");
        string[] rows = menu.Settings("Combat").Concat(menu.Settings("World")).Select(s => (s.Control as Button)?.Text ?? s.Label?.Text ?? "").ToArray();
        Check("Each of these has its switch", new[] { "Riposte", "Flow", "Thrusts find", "Edges go dull", "Hunger", "Blood and dirt" }.All(want => rows.Any(r => r.StartsWith(want))), string.Join(" | ", rows.Where(r => r.Length < 40)));
    }
}
