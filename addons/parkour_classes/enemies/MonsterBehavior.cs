using System;

namespace ParkourClasses;

// Monster behavior profiles for the enemy AI module (Chapter 1, Michael 2026-12-26).
// Pure decision logic, no nodes: bodies (Chapter1 props/foes) execute the returned action.
// Sentinel: slow chase, telegraphed slam. Sporecap: ranged puff, death cloud.
// Screecher bat: hunts noise, swoops. Quadruped: backlog spec in BACKLOG.md, states reserved.
public enum MonsterKind { Sentinel, Sporecap, Screecher, Quadruped }
public enum MonsterAction { Idle, Chase, TelegraphSlam, Slam, SporePuff, DeathCloud, Swoop, Flee }

public static class MonsterBehavior
{
    public static MonsterAction Decide(MonsterKind kind, float distance, float noiseRadius, float cooldown, bool dead = false)
    {
        if (dead) return kind == MonsterKind.Sporecap ? MonsterAction.DeathCloud : MonsterAction.Idle;
        return kind switch
        {
            MonsterKind.Sentinel => distance > 14f ? MonsterAction.Idle
                : distance <= 3.2f ? (cooldown <= 0f ? MonsterAction.TelegraphSlam : MonsterAction.Chase)
                : MonsterAction.Chase,
            MonsterKind.Sporecap => distance is > 4f and < 16f && cooldown <= 0f ? MonsterAction.SporePuff
                : distance <= 4f ? MonsterAction.Flee : MonsterAction.Idle,
            // Bats are blind: only noise inside its radius wakes a swoop.
            MonsterKind.Screecher => noiseRadius >= distance && cooldown <= 0f ? MonsterAction.Swoop : MonsterAction.Idle,
            _ => MonsterAction.Idle,   // quadruped not built yet (BACKLOG.md)
        };
    }

    public static float Speed(MonsterKind kind) => kind switch
    {
        MonsterKind.Sentinel => 1.6f, MonsterKind.Sporecap => 1.1f,
        MonsterKind.Screecher => 7.5f, _ => 0f,
    };

    public static float Cooldown(MonsterKind kind) => kind switch
    {
        MonsterKind.Sentinel => 3.5f, MonsterKind.Sporecap => 2.8f,
        MonsterKind.Screecher => 4f, _ => 0f,
    };

    // Player noise: crouch-walk silent, walk small, sprint/mantle/land loud.
    public static float NoiseRadius(float speed, bool sprinting, bool crouching, bool landedHard = false)
    {
        if (crouching && speed < 2.5f) return 0f;
        float r = speed < 0.5f ? 0f : speed < 3.5f ? 4f : 9f;
        if (sprinting) r = Math.Max(r, 14f);
        if (landedHard) r = Math.Max(r, 16f);
        return r;
    }
}
