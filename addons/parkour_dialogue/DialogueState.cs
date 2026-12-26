using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace ParkourDialogue;

// The whitelist .dialogue files may touch, passed as extraGameStates and
// referenced as State.… Host syncs stats/class/gold in before a Talk;
// flags persist on this instance across conversations (runtime-only, no
// save system yet — ToDictionary/FromDictionary ready for when one lands).
public partial class DialogueState : RefCounted
{
    [Export] public int Strength { get; set; } = 8;
    [Export] public int Endurance { get; set; } = 8;
    [Export] public int Wisdom { get; set; } = 8;
    [Export] public int Charisma { get; set; } = 8;
    [Export] public int Intellect { get; set; } = 8;
    [Export] public int Willpower { get; set; } = 8;
    [Export] public int Agility { get; set; } = 8;
    [Export] public int Gold { get; set; }

    public string ClassName { get; set; } = "";
    public string RaceName { get; set; } = "";

    private readonly Dictionary<string, bool> _flags = new();
    private readonly Dictionary<string, int> _rep = new();
    private readonly HashSet<string> _lore = new();
    private readonly HashSet<string> _items = new();

    public bool HasFlag(string flag) => _flags.TryGetValue(flag, out bool v) && v;
    public void SetFlag(string flag, bool value = true) => _flags[flag] = value;
    public bool ClassIs(string className) => ClassName == className;
    public bool RaceIs(string race) => RaceName == race;
    public int FactionRep(string faction) => _rep.GetValueOrDefault(faction);
    public void AddFactionRep(string faction, int delta) => _rep[faction] = FactionRep(faction) + delta;
    public bool KnowsLore(string topic) => _lore.Contains(topic);
    public void LearnLore(string topic) => _lore.Add(topic);
    public bool HasItem(string itemId) => _items.Contains(itemId);

    public Task GiveItem(string itemId) { _items.Add(itemId); return Task.CompletedTask; }
    public Task TakeGold(int amount) { Gold = System.Math.Max(0, Gold - amount); return Task.CompletedTask; }
    public Task StartQuest(string questId) { SetFlag("quest_" + questId); return Task.CompletedTask; }
    public Task AdvanceChapter(string chapterId) { SetFlag("chapter_" + chapterId); return Task.CompletedTask; }

    public Dictionary<string, bool> ToDictionary() => new(_flags);
    public void FromDictionary(Dictionary<string, bool> flags)
    {
        _flags.Clear();
        foreach (var (k, v) in flags) _flags[k] = v;
    }
}
