using Godot;

namespace SpellOrbs;

public enum OrbKind { None, Sonar, Lidar, Missile }

// Mana shared by the orbs
public sealed class OrbMana
{
    public const float Most = 100f, Regrowth = 5f;
    public float Now { get; private set; } = Most;

    public static float CostOf(OrbKind orb) => orb switch { OrbKind.Sonar => 30f, OrbKind.Lidar => 20f, OrbKind.Missile => MissileSpell.Magic.Mana, _ => 0f };

    public bool Spend(OrbKind orb)
    {
        if (orb == OrbKind.None || Now < CostOf(orb)) return false;
        Now -= CostOf(orb);
        return true;
    }

    public void Tick(float dt) => Now = Mathf.Min(Most, Now + Regrowth * dt);
}
