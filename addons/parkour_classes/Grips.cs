using Godot;

namespace ParkourClasses;

// Whether a blow knocks the weapon out of the hand: a heavy one on the arms, or on a guard, against how well its holder still grips it.
// A stick fighter's strip, a beat against someone open and a wrestler's lock don't ask.
public static class Grips
{
    public const float Hold = 60f;      // poise that breaks a normal grip for certain, fresh and unhurt
    public const float Sure = 0.25f;    // the share of it that never does
    public const float MostOdds = 0.75f, Guarded = 0.5f, Spent = 0.5f, Hurt = 0.4f;

    // 0 to 1
    public static float Odds(float grip, HitInfo hit, HitResult result, BodyZone? on)
    {
        if (hit.Boxing) return 0f;
        float load = hit.Poise * (result == HitResult.Blocked ? Guarded : result == HitResult.Hit && on is BodyZone.LeftArm or BodyZone.RightArm ? 1f : 0f);
        return load <= 0f ? 0f : Mathf.Clamp(load / grip - Sure, 0f, MostOdds) * LooseWeapon.Drops.Grip;
    }

    // Poise it stands up to: strength, breath and the hand itself
    public static float Of(Combatant who)
    {
        float breath = Mathf.Lerp(Spent, 1f, Mathf.Clamp(who.Stamina / Mathf.Max(who.FullStamina, 1f), 0f, 1f));
        float hand = Wounds.Enabled ? Mathf.Lerp(Hurt, 1f, Mathf.Clamp(who.Wounds.Health(BodyZone.RightArm), 0f, 1f)) : 1f;
        return Hold * who.Stats.Grip * breath * hand;
    }

    internal static void Test(Combatant who, HitInfo hit, HitResult result, float grip)
    {
        if (LooseWeapon.Drops.Grip <= 0f || result is not (HitResult.Hit or HitResult.Blocked) || who.HeldBy != null || !ClassController.HasWeapon(who)) return;
        float odds = Odds(grip, hit, result, who.LastHit);
        if (odds <= 0f || Wounds.Roll() >= odds) return;
        string what = ClassController.KnockLoose(who);
        if (what != null && hit.Source is { } source) ClassController.Of(source)?.Say($"Disarmed: {what}");
    }
}
