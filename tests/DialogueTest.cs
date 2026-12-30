using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using ParkourDialogue;

// Headless dialogue station: content parses, cues terminate, allowlist,
// Charisma-12 visible-disabled/allowed, mutation flag, Talk hygiene.
// Run: godot --headless --fixed-fps 60 --path . res://tests/dialogue_test.tscn
public partial class DialogueTest : Node
{
    private int _failures;
    private DialogueService _service;
    private Label _hud;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        AddChild(_hud = new Label { Text = "hud" });
        AddChild(_service = new DialogueService { Hud = _hud });
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Run()
    {
        string[] files = ["res://dialogue/common.dialogue", "res://dialogue/act1/chapter01_tavern.dialogue", "res://dialogue/act1/delve_intro.dialogue"];
        var members = typeof(DialogueState).GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name).ToHashSet();
        var delve = typeof(DelveTalk).GetMembers(BindingFlags.Public | BindingFlags.Instance).Select(m => m.Name).ToHashSet();
        foreach (string file in files)
        {
            var resource = GD.Load<Resource>(file);
            Check($"{file} parses", resource != null && resource.Get("cues").AsGodotDictionary().Count > 0);
            string text = FileAccess.GetFileAsString(file);
            Check($"{file} no random lines", !text.Contains("\n%") && !text.Contains("[["));
            foreach (Match m in Regex.Matches(text, @"(?:\$>|if)\s+([A-Za-z_][A-Za-z0-9_]*)"))
                Check($"{file} allowlist {m.Groups[1].Value}", (file == files[2] ? delve : members).Contains(m.Groups[1].Value));
        }

        var tavern = GD.Load<Resource>(files[1]);

        // Charisma 11: haggle visible but disabled; walk away ends Talk.
        var low = new DialogueState { Charisma = 11 };
        var seen = await Drive(tavern, low, choose: 2);
        Check("Charisma 11 haggle visible-disabled", seen.Disabled);
        Check("Walk away sets no flag", !low.HasFlag("mira_hired"));

        // Charisma 12: haggle allowed, mutation sets flag, pause/mouse/HUD restored.
        Input.MouseMode = Input.MouseModeEnum.Captured;
        var mouseBefore = Input.MouseMode;   // headless may not honour Captured
        var high = new DialogueState { Charisma = 12 };
        seen = await Drive(tavern, high, choose: 0);
        Check("Charisma 12 haggle allowed", !seen.Disabled);
        Check("Mutation flag set", high.HasFlag("mira_hired"));
        Check("Talk paused world", seen.Paused && seen.MouseVisible && seen.HudHidden);
        Check("Close restores pause/mouse/HUD",
            !GetTree().Paused && Input.MouseMode == mouseBefore && _hud.Visible);

        // Next conversation differs because of the flag.
        seen = await Drive(tavern, high, choose: -1);
        Check("Flag changes next conversation", seen.FirstLine.Contains("Still the deal"));

        // Common cues terminate; danger refuses Talk.
        await Drive(GD.Load<Resource>(files[0]), new DialogueState(), choose: -1, cue: "greeting");
        await Drive(GD.Load<Resource>(files[0]), new DialogueState(), choose: -1, cue: "farewell");
        _service.InDanger = () => true;
        Check("Talk refused in danger", !await _service.StartTalk(tavern, "start", new DialogueState()));
        _service.InDanger = () => false;
    }

    private record Seen(bool Disabled, bool Paused, bool MouseVisible, bool HudHidden, string FirstLine);

    // Start Talk and drive the balloon: pick response `choose` when offered
    // (-1 = advance only), recording first-line/response/hygiene evidence.
    private async Task<Seen> Drive(Resource resource, DialogueState state, int choose, string cue = "start")
    {
        var task = _service.StartTalk(resource, cue, state);
        bool disabled = false, paused = false, mouse = false, hudHidden = false;
        string first = "";
        for (int i = 0; i < 600 && !task.IsCompleted; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var balloon = _service.Balloon;
            if (balloon == null) continue;
            paused |= GetTree().Paused;
            mouse |= Input.MouseMode == Input.MouseModeEnum.Visible;
            hudHidden |= !_hud.Visible;
            if (first == "") first = balloon.BodyText;
            if (balloon.ResponseCount > 0)
            {
                disabled = balloon.ResponseDisabled(0);
                if (!balloon.ChooseResponse(choose)) balloon.ChooseResponse(balloon.ResponseCount - 1);
            }
            else balloon.Advance();
        }
        Check("Talk terminates", task.IsCompleted && await task);
        return new Seen(disabled, paused, mouse, hudHidden, first);
    }

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {name}{(ok || detail == "" ? "" : " — " + detail)}");
        if (!ok) _failures++;
    }
}
