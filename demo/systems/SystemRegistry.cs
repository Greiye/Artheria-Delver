using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// Which systems are on. Two sets, RimWorld-style:
//   Pending — what the Systems screen shows and what is saved. Flipping a big
//             (restart) system changes Pending only.
//   Active  — what this run actually loaded, read once at startup from Pending.
// Live systems (sound, meters, hit impact...) apply the moment they flip.
// Dependencies: turning a system on turns its needs on; turning a need off
// turns everything standing on it off, and says so. Conflicts refuse with a
// plain warning instead of crashing. Nothing here loads a scene: callers ask
// IsOn(id) before they make a system's nodes, so off means not made where the
// making is ours to skip, and gated where it is not (see docs/systems.md).
public static class SystemRegistry
{
    private static HashSet<string> _pending, _active;
    public static string LastMessage { get; private set; } = "";

    public static IReadOnlyCollection<string> Pending => _pending;
    public static IReadOnlyCollection<string> Active => _active;
    public static bool NeedsRestart => _pending.Any(id => SystemCards.Of(id).Restart && !_active.Contains(id))
        || _active.Any(id => SystemCards.Of(id).Restart && !_pending.Contains(id));

    // Read once per process: Active is the saved set, so a restart is what
    // applies big-system flips. Tests point OptionsStore.File at a scratch
    // file and call Reload to act out a restart.
    public static void EnsureLoaded()
    {
        if (_pending != null) return;
        Reload();
    }

    public static void Reload()
    {
        var saved = OptionsStore.ReadSection("systems");
        _pending = new HashSet<string>(SystemCards.All.Where(c => c.DefaultOn).Select(c => c.Id));
        foreach (var card in SystemCards.All)
            if (saved.TryGetValue(card.Id, out var value) && value.VariantType == Variant.Type.Bool)
                if (value.AsBool()) _pending.Add(card.Id); else _pending.Remove(card.Id);
        Resolve(_pending, out var notes);
        foreach (string note in notes) Log("registry", note);
        _active = new HashSet<string>(_pending);
        ApplySettings();
    }

    public static bool IsOn(string id) { EnsureLoaded(); return _active.Contains(id); }
    public static bool PendingOn(string id) { EnsureLoaded(); return _pending.Contains(id); }

    // Why a switch looks greyed: a need is off, so this system cannot run yet.
    // The switch still works — flipping it turns the needs on too.
    public static string BlockedBy(string id)
    {
        EnsureLoaded();
        var missing = SystemCards.Of(id).Deps.Where(d => !_pending.Contains(d)).Select(d => SystemCards.Of(d).Name);
        return missing.Any() ? "Needs " + string.Join(", ", missing) : "";
    }

    public static bool SetPending(string id, bool on)
    {
        EnsureLoaded();
        var card = SystemCards.Of(id);
        if (card.Locked && !on) { Say($"{card.Name} is core. It stays on."); return false; }
        if (on)
        {
            var clash = card.Conflicts.FirstOrDefault(c => _pending.Contains(c));
            if (clash != null)
            {
                Say($"{card.Name} cannot run with {SystemCards.Of(clash).Name}. Turn that off first.");
                return false;
            }
            var added = new List<string>();
            void Add(string at)
            {
                if (!_pending.Add(at)) return;
                added.Add(SystemCards.Of(at).Name);
                foreach (string dep in SystemCards.Of(at).Deps) Add(dep);
            }
            Add(id);
            added.Remove(card.Name);
            Say(added.Count == 0 ? $"{card.Name} on."
                : $"{card.Name} on. Also turned on: {string.Join(", ", added)}.");
        }
        else
        {
            var removed = new List<string>();
            void Remove(string at)
            {
                if (!_pending.Remove(at)) return;
                removed.Add(SystemCards.Of(at).Name);
                foreach (var other in SystemCards.All.Where(c => c.Deps.Contains(at))) Remove(other.Id);
            }
            Remove(id);
            removed.Remove(card.Name);
            Say(removed.Count == 0 ? $"{card.Name} off."
                : $"{card.Name} off. Also turned off, they need it: {string.Join(", ", removed)}.");
        }
        RefreshActiveLive();
        Save();
        return true;
    }

    private static void Say(string message) => LastMessage = message;

    // Live systems follow Pending at once; restart systems keep the set this
    // run loaded until the game restarts.
    private static void RefreshActiveLive() =>
        _active = new HashSet<string>(_active.Where(i => SystemCards.Of(i).Restart)
            .Concat(_pending.Where(i => SystemCards.Of(i).Live)));

    // Make a set legal: core on, needs pulled in, conflicts dropped (the one
    // named first in the card list wins). Returns what had to change.
    public static void Resolve(HashSet<string> set, out List<string> notes)
    {
        notes = new List<string>();
        foreach (var card in SystemCards.All.Where(c => c.Locked))
            if (set.Add(card.Id)) notes.Add($"{card.Name} is core, turned back on.");
        bool grew = true;
        while (grew)
        {
            grew = false;
            foreach (var card in SystemCards.All.Where(c => set.Contains(c.Id)))
                foreach (string dep in card.Deps)
                    if (set.Add(dep)) { grew = true; notes.Add($"{card.Name} needs {SystemCards.Of(dep).Name}, turned on."); }
        }
        foreach (var card in SystemCards.All.Where(c => set.Contains(c.Id)))
            foreach (string clash in card.Conflicts.Where(set.Contains))
            {
                set.Remove(clash);
                notes.Add($"{card.Name} and {SystemCards.Of(clash).Name} cannot both run. {SystemCards.Of(clash).Name} turned off.");
            }
    }

    public static List<string> Warnings(HashSet<string> set)
    {
        var copy = new HashSet<string>(set);
        Resolve(copy, out var notes);
        return notes;
    }

    // --- presets: one tap sets the whole board

    public static readonly (string Name, string Blurb, string[] On)[] Presets =
    [
        ("Chapter 1", "The delve as written: dialogue, classes, weapons, monsters, loot, torch.",
            ["core", "classes", "weapons", "crafting", "enemies", "allies", "enemy-minds", "body", "hit-impact",
             "dialogue", "chapter1", "monsters", "loot", "torch", "limited-sight", "noise-map", "building", "props",
             "capture", "sound", "hud", "slow-motion", "tent-cutaway", "languages"]),
        ("Training", "The map and the yard: enemies, allies, props, buildings, crafting. No chapter.",
            ["core", "classes", "weapons", "crafting", "enemies", "allies", "enemy-minds", "campaign", "body",
             "hit-impact", "dialogue", "building", "props", "capture", "sound", "hud", "slow-motion", "tent-cutaway"]),
        ("WIP Test", "Everything that exists, plus debug mode. For testing new work.",
            ["core", "classes", "weapons", "crafting", "enemies", "allies", "enemy-minds", "body", "hit-impact",
             "dialogue", "chapter1", "monsters", "loot", "torch", "limited-sight", "noise-map", "building", "props",
             "capture", "sound", "hud", "slow-motion", "tent-cutaway", "debug", "languages"]),
        ("Performance", "The lean set: movement, classes, weapons, enemies. Little else is made.",
            ["core", "classes", "weapons", "enemies", "hud"]),
        ("Explore", "No combat: walk the chapter and the yard. Monsters, enemies and wounds off.",
            ["core", "classes", "weapons", "dialogue", "chapter1", "loot", "torch", "limited-sight", "noise-map",
             "building", "props", "capture", "sound", "hud", "slow-motion", "tent-cutaway", "languages"]),
    ];

    public static void ApplyPreset(string name)
    {
        EnsureLoaded();
        var preset = Presets.First(p => p.Name == name);
        _pending = new HashSet<string>(preset.On);
        Resolve(_pending, out var notes);
        RefreshActiveLive();
        Save();
        Say($"Preset {name} set." + (notes.Count > 0 ? " " + string.Join(" ", notes) : "")
            + (NeedsRestart ? " Restart to apply the big systems." : ""));
    }

    // --- saving, profile snapshot, settings

    private static void Save()
    {
        OptionsStore.WriteSection("systems",
            SystemCards.All.ToDictionary(c => c.Id, c => Variant.From(_pending.Contains(c.Id))));
    }

    // The profile remembers the set it was played with. Entering a module
    // stamps it; coming back with a different set warns before anything loads.
    public static void StampProfile()
    {
        EnsureLoaded();
        OptionsStore.WriteSection("profile",
            SystemCards.All.ToDictionary(c => c.Id, c => Variant.From(_pending.Contains(c.Id))));
    }

    public static List<string> ProfileDiff()
    {
        EnsureLoaded();
        var saved = OptionsStore.ReadSection("profile");
        if (saved.Count == 0) return [];
        var diff = new List<string>();
        foreach (var card in SystemCards.All)
            if (saved.TryGetValue(card.Id, out var value) && value.AsBool() != _pending.Contains(card.Id))
                diff.Add($"{card.Name} was {(value.AsBool() ? "on" : "off")}, now {(_pending.Contains(card.Id) ? "on" : "off")}");
        return diff;
    }

    public static void UseProfileSet()
    {
        var saved = OptionsStore.ReadSection("profile");
        _pending = new HashSet<string>(SystemCards.All
            .Where(c => saved.TryGetValue(c.Id, out var v) && v.AsBool()).Select(c => c.Id));
        Resolve(_pending, out _);
        RefreshActiveLive();
        Save();
        Say("Back to the set this profile was played with."
            + (NeedsRestart ? " Restart to apply the big systems." : ""));
    }

    private static void ApplySettings()
    {
        var saved = OptionsStore.ReadSection("system_settings");
        foreach (var card in SystemCards.All)
            foreach (var setting in card.Settings)
                if (saved.TryGetValue(setting.Key, out var value))
                    Run(card.Id, () => setting.Set(Math.Clamp(value.AsDouble(), setting.Min, setting.Max)));
    }

    public static void SaveSetting(SystemCard card, SystemSetting setting)
    {
        var saved = OptionsStore.ReadSection("system_settings");
        saved[setting.Key] = Variant.From(setting.Get());
        OptionsStore.WriteSection("system_settings", saved);
        Log(card.Id, $"{setting.Label} = {setting.Get():0.##}{setting.Unit}");
    }

    // --- error log names the guilty system

    public static void Log(string id, string message) => GD.Print($"[systems:{id}] {message}");

    public static void Run(string id, Action work)
    {
        try { work(); }
        catch (Exception e) { GD.PushError($"[systems:{id}] failed: {e.Message}"); }
    }

    // Live gates on the player, applied when a scene's menu settles and after
    // a live flip. Restart systems are read where their nodes are made; the
    // ones here are already-built parts of the player, so off means gated.
    // At scene start this only gates OFF systems off: the pause menu's own
    // options own what "on" looks like (meters default off, debug defaults
    // per scene). After a live flip on the Systems screen, liveFlip sets the
    // live systems both ways, because the player just asked for it.
    public static void Enforce(DemoPlayer player, bool liveFlip = false)
    {
        EnsureLoaded();
        bool Gate(string id) => liveFlip || !IsOn(id);
        Run("enemies", () => { if (!IsOn("enemies")) { player.Enemies = false; player.FoesOn = false; } });
        Run("allies", () => { if (!IsOn("allies")) player.AlliesOn = false; });
        Run("enemy-minds", () => { if (!IsOn("enemy-minds")) { player.FoeTuning.Mind = false; player.AllyTuning.Mind = false; } });
        Run("body", () => { if (Gate("body")) player.BodyParts = IsOn("body"); });
        Run("hit-impact", () => { if (Gate("hit-impact")) HitImpact.Enabled = IsOn("hit-impact"); });
        Run("hud", () => { if (Gate("hud")) player.MetersOnScreen = IsOn("hud"); });
        Run("slow-motion", () => { if (Gate("slow-motion")) player.SlowMotion.Allowed = IsOn("slow-motion"); });
        Run("debug", () => { if (Gate("debug")) GameMode.Debug = IsOn("debug"); });
        Run("sound", () =>
        {
            if (!Gate("sound")) return;
            bool on = IsOn("sound");
            MenuSounds.Enabled = on;
            if (player.Music != null) player.Music.Enabled = on;
            if (player.Ambience != null) player.Ambience.VolumeDb = on ? -4f : -80f;
            if (player.HitSounds != null) player.HitSounds.Enabled = on;
        });
        Run("capture", () =>
        {
            if (Gate("capture") && player.Capture != null)
                player.Capture.ProcessMode = IsOn("capture") ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
        });
        Run("props", () => { if (player.PropSpots != null) player.PropSpots.On = IsOn("props"); });
    }
}
