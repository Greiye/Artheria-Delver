using System;
using System.Collections.Generic;

// Chapter 1 pure rules (plan defaults locked 2026-12-26). No Godot nodes: unit-testable.
public static class Chapter1Rules
{
    public enum Tier { Fail, Pass, Great }

    // Visible Charisma check: thresholds shown to the player before choosing.
    public static Tier Haggle(int charisma, int push = 0)
    {
        int need = push * 4;                       // second push is harder
        return charisma >= 14 + need ? Tier.Great
             : charisma >= 10 + need ? Tier.Pass
             : Tier.Fail;
    }

    // Pushing again risks dropping a tier: result is the worse of the two rolls' tiers
    // unless the harder check still passes at the higher tier.
    public static Tier Push(int charisma, Tier current)
    {
        Tier harder = Haggle(charisma, 1);
        return harder >= current ? harder : (Tier)Math.Max(0, (int)current - 1);
    }

    public static string[] Loan(Tier tier) => tier switch
    {
        Tier.Great => ["torch", "rope", "grapple"],
        Tier.Pass => ["torch", "rope"],
        _ => ["torch"],
    };

    // Depth stamina caps: Floor 1 1.00, Floor 2 0.60, Floor 3 recovering 0.75 -> 1.00.
    public static float StaminaCap(int floor, float floor3Progress = 0f) => floor switch
    {
        1 => 1.00f,
        2 => 0.60f,
        3 => 0.75f + 0.25f * Math.Clamp(floor3Progress, 0f, 1f),
        _ => 1.00f,
    };

    // Traps/monsters: stamina first, HP second, nothing one-shots in Chapter 1.
    public static (float Stamina, float Health) TrapHit(float stamina, float power = 30f)
    {
        float staminaHit = Math.Min(stamina, power);
        float healthHit = Math.Min(12f, (power - staminaHit) * 0.4f);
        return (staminaHit, healthHit);
    }

    // Collapse: 3 loot rooms seal 30 s apart.
    public static int SealedRooms(float collapseSeconds) =>
        Math.Clamp((int)(collapseSeconds / 30f), 0, 3);

    // Golem: phase 2 at half core; sentinel trickle capped at 2 alive.
    public static int GolemPhase(float core, float coreMax) => core > coreMax * 0.5f ? 1 : 2;
    public static bool CanSpawnSentinel(int alive) => alive < 2;

    // Difficulty/accessibility (options sliders, persisted via OptionsStore).
    public static float TrapDamageScale = 1f;    // 0.25..1.5
    public static float SlowTimeAssist = 1f;     // >1 drains charge slower
    public static float TextScale = 1f;          // 0.8..1.6 subtitle/UI text
    // Per-system settings from the Systems screen (persisted in options.cfg).
    public static float MonsterDamageScale = 1f; // 0..3, monster hits only
    public static float RelicStaminaBonus = 0.08f;
    public static float TorchBurnSeconds = 120f;
    public static float SightMetres = 18f;       // 8..40, how far you see below ground with a full torch
    public static float NoiseScale = 1f;         // 0..2, how far monsters hear you

    public static float TrapPower(float basePower) => basePower * Math.Clamp(TrapDamageScale, 0.25f, 1.5f);
    public static float TorchRadius(float burn01) => 2f + 7f * Math.Clamp(burn01, 0f, 1f);
    // Metres. A dead torch leaves a third, enough to see what is hitting you. `climbed` 0..1 is the way out: daylight comes back.
    public static float SightRange(float burn01, float climbed = 0f) =>
        SightMetres * (1f + 2f * Math.Clamp(burn01, 0f, 1f)) / 3f + 60f * Math.Clamp(climbed, 0f, 1f);
    public static int HubPrice(string card) => card switch { "buyout" => 200, "upgrade" => 300, _ => 0 };

    public static string Recap(float seconds, int gold, int deaths, Tier tier, IEnumerable<string> verbs) =>
        $"Time {seconds / 60f:0}:{seconds % 60f:00}   Gold {gold}   Deaths {deaths}   Haggle {tier}\n" +
        $"Verbs learned: {string.Join(", ", verbs)}";
}
