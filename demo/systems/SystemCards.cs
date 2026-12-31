using System;
using BuildingModule;
using ParkourClasses;
using ParkourMovement;
using ParkourSports;

// The ID card every toggleable system carries, RimWorld-style: name, what it does,
// what it needs (Deps), what it cannot run with (Conflicts), whether flipping it
// needs a restart, and its own settings. Only systems that exist in the repo get
// a card.
public sealed record SystemSetting(string Key, string Label, double Min, double Max, double Step,
    Func<double> Get, Action<double> Set, string Unit = "");

public sealed record SystemCard(string Id, string Name, string Blurb,
    string[] Deps, string[] Conflicts, bool Restart, bool Locked, bool DefaultOn,
    SystemSetting[] Settings)
{
    public bool Live => !Restart;
}

public static class SystemCards
{
    private static SystemSetting S(string key, string label, double min, double max, double step,
        Func<double> get, Action<double> set, string unit = "") => new(key, label, min, max, step, get, set, unit);

    public static readonly SystemCard[] All =
    [
        new("core", "Movement core", "Running, vaulting, climbing, flipping. Everything else stands on this.",
            [], [], Restart: true, Locked: true, DefaultOn: true, []),
        new("classes", "Classes", "Class kits and their moves: Default Fighter, Boxer, Gunslinger and the rest.",
            ["core"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("classes.combat-weight", "Combat weight", 0, 2.5, 0.1,
                () => CombatTempo.Weight, v => CombatTempo.Weight = (float)v)]),
        new("weapons", "Weapons", "Carried weapons, the wheel, familiarity with each one.",
            ["core"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("weapons.shield-bounces", "Bounces of a thrown shield", 0, 8, 1,
                () => ShieldRules.Bounces, v => ShieldRules.Bounces = (int)v)]),
        new("crafting", "Weapon crafting", "The bench: whittle, knap and bind your own knife, club or hammer.",
            ["weapons"], [], Restart: true, Locked: false, DefaultOn: true, []),
        new("enemies", "Enemies", "Practice dummies and fighting enemies on the training map.",
            ["classes"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("enemies.foe-health", "Enemy health", 10, 500, 5,
                () => TavernCampaign.Rules.FoeHealth * 100, v => TavernCampaign.Rules.FoeHealth = (float)v / 100f, "%")]),
        new("allies", "Allies", "Friendly fighters who follow and fight beside you.",
            ["classes"], [], Restart: true, Locked: false, DefaultOn: true, []),
        new("enemy-minds", "Enemy minds", "Enemies hear, suspect and learn. Off, they only react to sight.",
            ["enemies"], [], Restart: true, Locked: false, DefaultOn: true, []),
        new("campaign", "Tavern campaign", "Waves in the back room, then the boss. Chapter 1 runs its own tavern, so the two cannot both be on.",
            ["enemies"], ["chapter1"], Restart: true, Locked: false, DefaultOn: false,
            [S("campaign.waves", "Waves", 1, 10, 1,
                () => TavernCampaign.Rules.Waves, v => TavernCampaign.Rules.Waves = (int)v)]),
        new("body", "Body parts and wounds", "Health for each body part, bleeding, breaks, crawling. Off is one health bar.",
            ["classes"], [], Restart: false, Locked: false, DefaultOn: true,
            [S("body.healing", "Healing speed", 0, 5, 0.25,
                () => Wounds.Rules.Healing * 100, v => Wounds.Rules.Healing = (float)v / 100f, "%"),
             S("body.head-damage", "Damage to the head", 50, 500, 25,
                () => Wounds.Rules.HeadDamage * 100, v => Wounds.Rules.HeadDamage = (float)v / 100f, "%")]),
        new("hit-impact", "Hit impact", "Freeze, shake, rumble and sparks when a hit lands.",
            ["core"], [], Restart: false, Locked: false, DefaultOn: true,
            [S("hit-impact.shake", "Camera shake", 0, 300, 10,
                () => HitImpact.Rules.Shake * 100, v => HitImpact.Rules.Shake = (float)v / 100f, "%"),
             S("hit-impact.freeze", "Freeze", 0, 300, 10,
                () => HitImpact.Rules.Freeze * 100, v => HitImpact.Rules.Freeze = (float)v / 100f, "%")]),
        new("dialogue", "Dialogue", "Talking, haggling and the speech balloon.",
            ["core"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("dialogue.text-size", "Subtitle text size", 80, 160, 10,
                () => Chapter1Rules.TextScale * 100, v => Chapter1Rules.TextScale = (float)v / 100f, "%")]),
        new("chapter1", "Chapter 1: Project Delve", "The night market, the tavern, the temple, the giant and the collapse.",
            ["dialogue", "classes", "weapons"], ["campaign"], Restart: true, Locked: false, DefaultOn: true,
            [S("chapter1.trap-damage", "Trap damage", 25, 150, 5,
                () => Chapter1Rules.TrapDamageScale * 100, v => Chapter1Rules.TrapDamageScale = (float)v / 100f, "%"),
             S("chapter1.slow-time", "Slow-time assist", 50, 250, 10,
                () => Chapter1Rules.SlowTimeAssist * 100, v => Chapter1Rules.SlowTimeAssist = (float)v / 100f, "%")]),
        new("monsters", "Dungeon monsters", "Sentinel, sporecap and screecher on Floor 2. Off, they are never made.",
            ["chapter1"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("monsters.damage", "Monster damage", 0, 300, 10,
                () => Chapter1Rules.MonsterDamageScale * 100, v => Chapter1Rules.MonsterDamageScale = (float)v / 100f, "%")]),
        new("loot", "Dungeon loot", "Relics, tonics and lore tablets in the dungeon. Off, they are never placed.",
            ["chapter1"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("loot.relic-bonus", "Relic stamina bonus", 0, 25, 1,
                () => Chapter1Rules.RelicStaminaBonus * 100, v => Chapter1Rules.RelicStaminaBonus = (float)v / 100f, "%")]),
        new("torch", "Torch and braziers", "The pooled torch light and brazier lights in the dungeon. Off, no lights are made.",
            ["chapter1"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("torch.burn", "Torch burn time", 30, 600, 10,
                () => Chapter1Rules.TorchBurnSeconds, v => Chapter1Rules.TorchBurnSeconds = (float)v, " s")]),
        new("limited-sight", "Limited sight", "Below ground you only see as far as your torch carries. It shrinks as the torch burns down. Off, you see the whole floor.",
            ["chapter1"], [], Restart: false, Locked: false, DefaultOn: true,
            [S("limited-sight.range", "Sight with a full torch", 8, 40, 1,
                () => Chapter1Rules.SightMetres, v => Chapter1Rules.SightMetres = (float)v, " m")]),
        new("noise-map", "Noise and sketch map", "How loud you are, shown on screen, and the sketch map of visited floors.",
            ["chapter1"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("noise-map.noise", "Noise radius", 0, 200, 10,
                () => Chapter1Rules.NoiseScale * 100, v => Chapter1Rules.NoiseScale = (float)v / 100f, "%")]),
        new("building", "Building yard", "Buildings from the BuildingModule, and dropping in your own .building.json.",
            ["core"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("building.breakable", "Blocks can break (0 no, 1 yes)", 0, 1, 1,
                () => Building.Rules.Breakable ? 1 : 0, v => Building.Rules.Breakable = v > 0.5),
             S("building.collapse", "Blocks fall without support (0 no, 1 yes)", 0, 1, 1,
                () => Building.Rules.Collapse ? 1 : 0, v => Building.Rules.Collapse = v > 0.5),
             S("building.toughness", "Block toughness", 25, 500, 25,
                () => Building.Rules.Toughness * 100, v => Building.Rules.Toughness = (float)v / 100f, "%")]),
        new("props", "Props", "Things to grab, throw and break. Off, they are never placed.",
            ["core"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("props.toughness", "Prop toughness", 25, 500, 25,
                () => Prop.Rules.Toughness * 100, v => Prop.Rules.Toughness = (float)v / 100f, "%")]),
        new("capture", "Photo and recorder", "Take photos and record clips of play.",
            ["core"], [], Restart: false, Locked: false, DefaultOn: true, []),
        new("sound", "Sound and music", "Movement and fight sounds, fight music, hall ambience, menu clicks.",
            ["core"], [], Restart: false, Locked: false, DefaultOn: true,
            [S("sound.master", "Master volume", 0, 100, 5,
                () => AudioBuses.Percent(AudioBuses.Master), v => AudioBuses.SetPercent(AudioBuses.Master, (float)v), "%")]),
        new("hud", "Meters and hints", "Stamina and grip meters and move hints on screen.",
            ["core"], [], Restart: false, Locked: false, DefaultOn: true, []),
        new("slow-motion", "Slow motion", "The slow-motion button for practice.",
            ["core"], [], Restart: false, Locked: false, DefaultOn: true, []),
        new("debug", "Debug mode", "Top stats on screen, nothing runs out. For testing.",
            ["core"], [], Restart: false, Locked: false, DefaultOn: false, []),
        new("basketball", "Basketball court", "Half a court beside the stat yard. Whoever steps on it is a Basketball Player until they leave.",
            ["classes"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("basketball.manual-dribble", "Dribbling (0 automatic, 1 a press for every bounce)", 0, 1, 1,
                () => BasketballKit.Rules.ManualDribble ? 1 : 0, v => BasketballKit.Rules.ManualDribble = v > 0.5),
             S("basketball.hoop-camera", "View follows the hoop (0 off, 1 on)", 0, 1, 1,
                () => BasketballKit.Rules.HoopCamera ? 1 : 0, v => BasketballKit.Rules.HoopCamera = v > 0.5)]),
        new("wip-professions", "WIP professions", "Sword-rider and Literal Trickster in the fenced WIP bay in the training range. Never in the dungeon. Off, the bay is not built.",
            ["classes"], [], Restart: true, Locked: false, DefaultOn: true, []),
        new("languages", "Languages", "The island teacher at her corner table in the tavern: elven to work out and talk in, and Japanese lessons. Elven is in the skill tree too, and a stone before the temple is written in it. Five more peoples speak their own in the Speakers' ring. Off, neither she nor the stone is made.",
            ["dialogue", "chapter1"], [], Restart: true, Locked: false, DefaultOn: true,
            [S("languages.mode", "Teacher speaks (1 elven, 2 Japanese, 3 both)", 1, 3, 1,
                () => LanguageCornerRules.ModeSetting, v => LanguageCornerRules.ModeSetting = v)]),
    ];

    public static SystemCard Of(string id) => Array.Find(All, c => c.Id == id);
}
