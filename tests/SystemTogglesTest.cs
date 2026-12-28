using System.IO;
using System.Linq;
using Godot;

// Run: godot --headless --fixed-fps 60 --path . res://tests/system_toggles_test.tscn
// The Systems screen's rules, against a throwaway options file: cards, core
// locked, dependencies both ways, conflicts refused with a warning, restart
// vs live, presets, profile memory, per-system settings, and the screen itself.
public partial class SystemTogglesTest : Node
{
    private int _failures, _checks;

    private void Check(string what, bool ok, string saw = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : $"  ({saw})")}");
    }

    public override async void _Ready()
    {
        OptionsStore.File = "user://system_toggles_test.cfg";
        string path = ProjectSettings.GlobalizePath(OptionsStore.File);
        if (File.Exists(path)) File.Delete(path);
        SystemRegistry.Reload();

        Cards();
        CoreLocked();
        Dependencies();
        Conflicts();
        RestartVsLive();
        Presets();
        Profile();
        Settings();
        await Screen();

        GD.Print(_failures == 0 ? $"ALL PASSED ({_checks} checks)" : $"{_failures} of {_checks} FAILED");
        if (File.Exists(path)) File.Delete(path);
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Cards()
    {
        Check("Every card has a name and blurb", SystemCards.All.All(c => c.Name != "" && c.Blurb != ""));
        Check("Every dependency and conflict is a real card",
            SystemCards.All.All(c => c.Deps.Concat(c.Conflicts).All(d => SystemCards.Of(d) != null)));
        Check("No card needs itself, directly or in a loop", SystemCards.All.All(c => !Reaches(c.Id, c.Id, [])));
        Check("Skate/tricking has no card (planning only)", SystemCards.All.All(c => !c.Id.Contains("skate") && !c.Id.Contains("trick")));
        Check("Major systems carry real settings",
            new[] { "classes", "enemies", "body", "chapter1", "monsters", "torch", "props", "sound" }
                .All(id => SystemCards.Of(id).Settings.Length > 0));
    }

    private static bool Reaches(string from, string target, System.Collections.Generic.HashSet<string> seen)
    {
        foreach (string dep in SystemCards.Of(from).Deps)
            if (dep == target || (seen.Add(dep) && Reaches(dep, target, seen))) return true;
        return false;
    }

    private void CoreLocked()
    {
        Check("Core starts on", SystemRegistry.IsOn("core"));
        Check("Core refuses to turn off", !SystemRegistry.SetPending("core", false) && SystemRegistry.PendingOn("core"));
        Check("Refusal says why", SystemRegistry.LastMessage.Contains("core"));
    }

    private void Dependencies()
    {
        SystemRegistry.ApplyPreset("Performance");
        Check("Performance leaves the chapter off", !SystemRegistry.PendingOn("chapter1"));
        Check("Chapter switch shows what it needs", SystemRegistry.BlockedBy("chapter1").Contains("Dialogue"));
        SystemRegistry.SetPending("chapter1", true);
        Check("Turning the chapter on pulls its needs on",
            SystemRegistry.PendingOn("dialogue") && SystemRegistry.PendingOn("classes") && SystemRegistry.PendingOn("weapons"));
        Check("And says so", SystemRegistry.LastMessage.Contains("Also turned on"));
        SystemRegistry.SetPending("dialogue", false);
        Check("Turning a need off turns dependents off",
            !SystemRegistry.PendingOn("chapter1") && !SystemRegistry.PendingOn("monsters"));
        Check("And says so", SystemRegistry.LastMessage.Contains("Also turned off"));
    }

    private void Conflicts()
    {
        SystemRegistry.ApplyPreset("Training");
        Check("Training has the campaign on, chapter off",
            SystemRegistry.PendingOn("campaign") && !SystemRegistry.PendingOn("chapter1"));
        Check("Chapter refuses while the campaign is on", !SystemRegistry.SetPending("chapter1", true));
        Check("Warning names the clash, no crash", SystemRegistry.LastMessage.Contains("Tavern campaign"));
        var warnings = SystemRegistry.Warnings(["core", "classes", "weapons", "dialogue", "chapter1", "campaign", "enemies"]);
        Check("A hand-made illegal set is reported", warnings.Any(w => w.Contains("cannot both run")), string.Join(" ", warnings));
    }

    private void RestartVsLive()
    {
        SystemRegistry.ApplyPreset("Chapter 1");
        SystemRegistry.Reload();    // act out a restart: pending becomes active
        Check("After restart the chapter is active", SystemRegistry.IsOn("chapter1") && !SystemRegistry.NeedsRestart);
        SystemRegistry.SetPending("monsters", false);
        Check("Big system flip waits for restart",
            SystemRegistry.IsOn("monsters") && !SystemRegistry.PendingOn("monsters") && SystemRegistry.NeedsRestart);
        SystemRegistry.SetPending("sound", false);
        Check("Live system flip applies at once", !SystemRegistry.IsOn("sound"));
        SystemRegistry.Reload();
        Check("Restart applies the big flip", !SystemRegistry.IsOn("monsters") && !SystemRegistry.NeedsRestart);
    }

    private void Presets()
    {
        foreach (var (name, _, _) in SystemRegistry.Presets)
        {
            SystemRegistry.ApplyPreset(name);
            Check($"Preset {name} is a legal set",
                SystemRegistry.Warnings([.. SystemRegistry.Pending]).Count == 0
                && SystemRegistry.PendingOn("core"));
        }
        SystemRegistry.ApplyPreset("Explore");
        Check("Explore is no-combat",
            !SystemRegistry.PendingOn("enemies") && !SystemRegistry.PendingOn("monsters") && SystemRegistry.PendingOn("chapter1"));
        SystemRegistry.ApplyPreset("WIP Test");
        Check("WIP Test has debug on", SystemRegistry.PendingOn("debug"));
    }

    private void Profile()
    {
        SystemRegistry.ApplyPreset("Chapter 1");
        SystemRegistry.StampProfile();
        Check("Same set, no warning", SystemRegistry.ProfileDiff().Count == 0);
        SystemRegistry.SetPending("loot", false);
        var diff = SystemRegistry.ProfileDiff();
        Check("Different set warns, naming the change", diff.Any(d => d.Contains("Dungeon loot")), string.Join("; ", diff));
        SystemRegistry.UseProfileSet();
        Check("Going back restores the profile set", SystemRegistry.PendingOn("loot") && SystemRegistry.ProfileDiff().Count == 0);
    }

    private void Settings()
    {
        var card = SystemCards.Of("torch");
        var setting = card.Settings[0];
        setting.Set(300);
        SystemRegistry.SaveSetting(card, setting);
        Chapter1Rules.TorchBurnSeconds = 120f;
        SystemRegistry.Reload();
        Check("Per-system setting survives a restart", Chapter1Rules.TorchBurnSeconds == 300f,
            Chapter1Rules.TorchBurnSeconds.ToString());
        setting.Set(120);
        SystemRegistry.SaveSetting(card, setting);
    }

    private async System.Threading.Tasks.Task Screen()
    {
        var screen = new SystemsScreen();
        AddChild(screen);
        screen.Open();
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var switches = screen.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>().ToArray();
        Check("Screen lists every system", switches.Length == SystemCards.All.Length, switches.Length.ToString());
        var coreSwitch = switches.First(b => b.Name == "Switchcore");
        coreSwitch.SetPressed(false);
        Check("Core switch refuses on screen and stays on",
            coreSwitch.ButtonPressed && SystemRegistry.PendingOn("core"));
        SystemRegistry.SetPending("monsters", false);
        screen.Open();
        var banner = (Label)screen.FindChild("SystemsBanner", true, false);
        Check("Banner owes a restart after a big flip", banner.Text.Contains("Restart"), banner.Text);
        var detail = (Label)screen.FindChild("SystemsDetail", true, false);
        GD.Print($"screen size {screen.Size} banner {banner.Size} detail {detail.Size} first switch {switches[0].Size} at {switches[0].GlobalPosition}");
        Check("Detail card shows needs and conflicts", detail.Text.Contains("Needs:") && detail.Text.Contains("Cannot run with:"));
        screen.QueueFree();
    }
}
