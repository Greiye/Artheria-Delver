using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

// Persistence for the corner teacher, split the locked way: character
// knowledge in the save (the OptionsStore section the systems/profile use,
// there is no per-character save file yet), player mastery global in
// user://languages_mastery.json. Tests point both at scratch paths.
public static class LanguageCornerStore
{
    public static string MasteryFile = "user://languages_mastery.json";
    private const string Section = "language_character";

    public static LanguageCharacter LoadCharacter()
    {
        var who = new LanguageCharacter();
        var saved = OptionsStore.ReadSection(Section);
        if (saved.TryGetValue("hearts", out var hearts)) who.Hearts = hearts.AsInt32();
        if (saved.TryGetValue("elven_scene", out var scene)) who.SceneAt = scene.AsInt32();
        foreach (string pair in List(saved, "guesses"))
        {
            var bits = pair.Split('=', 2);
            if (bits.Length == 2) who.Guesses[bits[0]] = bits[1];
        }
        foreach (string id in List(saved, "validated")) if (Elven.Word(id) != null) who.Validated.Add(id);
        foreach (string pair in List(saved, "elven_seen"))
        {
            var bits = pair.Split('=', 2);
            if (bits.Length == 2)
                who.SeenIn[bits[0]] = bits[1].Split(',', System.StringSplitOptions.RemoveEmptyEntries)
                    .Select(int.Parse).ToHashSet();
        }
        return who;
    }

    public static void SaveCharacter(LanguageCharacter who) =>
        OptionsStore.WriteSection(Section, new Dictionary<string, Variant>
        {
            ["hearts"] = who.Hearts,
            ["elven_scene"] = who.SceneAt,
            ["guesses"] = who.Guesses.Select(p => $"{p.Key}={p.Value}").ToArray(),
            ["validated"] = who.Validated.ToArray(),
            ["elven_seen"] = who.SeenIn.Select(p => $"{p.Key}={string.Join(",", p.Value.Order())}").ToArray(),
        });

    private static string[] List(Dictionary<string, Variant> saved, string key) =>
        saved.TryGetValue(key, out var value) ? value.AsStringArray() : [];

    private sealed class MasteryDto
    {
        public string[] EverValidated { get; set; } = [];
        public bool KanaDone { get; set; }
        public int LessonSessions { get; set; }
        public string[] PhrasesHeard { get; set; } = [];
    }

    public static LanguageMastery LoadMastery()
    {
        var mastery = new LanguageMastery();
        if (!FileAccess.FileExists(MasteryFile)) return mastery;
        try
        {
            var dto = JsonSerializer.Deserialize<MasteryDto>(FileAccess.GetFileAsString(MasteryFile));
            if (dto == null) return mastery;
            mastery.EverValidated = dto.EverValidated.ToHashSet();
            mastery.KanaDone = dto.KanaDone;
            mastery.LessonSessions = dto.LessonSessions;
            mastery.PhrasesHeard = dto.PhrasesHeard.ToHashSet();
        }
        catch (System.Exception) { /* a corrupt mastery file means starting fresh, never a crash */ }
        return mastery;
    }

    public static void SaveMastery(LanguageMastery mastery)
    {
        var dto = new MasteryDto
        {
            EverValidated = [.. mastery.EverValidated],
            KanaDone = mastery.KanaDone,
            LessonSessions = mastery.LessonSessions,
            PhrasesHeard = [.. mastery.PhrasesHeard],
        };
        using var file = FileAccess.Open(MasteryFile, FileAccess.ModeFlags.Write);
        file?.StoreString(JsonSerializer.Serialize(dto));
    }
}
