using System;

namespace ArannaLike.Core;

/// <summary>
/// Combat rules: cooldown, range check, damage roll, death and XP reward.
/// A successful hit knocks the victim back and briefly stuns it (the victim cannot attack).
/// Kept free of Godot types so it can be unit-tested.
/// </summary>
public sealed class CombatSystem : ISystem
{
    private readonly Rng _rng;

    public CombatSystem(Rng rng) => _rng = rng;

    /// <summary>Knockback impulse (m/s) applied to the victim on a successful hit.</summary>
    public float KnockbackSpeed = 7.5f;

    /// <summary>Stun duration (seconds) on a successful hit: the victim cannot attack meanwhile.</summary>
    public float StunDuration = 0.45f;

    /// <summary>Raised once per successful hit: (attacker, victim, damage).</summary>
    public event Action<int, int, float>? HitLanded;

    /// <summary>Raised when an entity with <see cref="EnemyTag"/> dies: (entity, killer).</summary>
    public event Action<int, int>? EnemyDied;

    public event Action<int, int>? LevelGained;

    public void Update(EcsWorld world, float delta)
    {
        foreach (var (attacker, attack) in world.Query<MeleeAttack>())
        {
            if (!world.Has<Health>(attacker))
            {
                continue;
            }
            ref var melee = ref world.Get<MeleeAttack>(attacker);
            // The attack timer always runs: one full turn of the HUD ring equals the
            // cooldown between two attacks. When it reaches 0 (ring at 360 degrees) the
            // character is ready; the next attack fires as soon as a target is in range.
            if (!world.Get<Health>(attacker).Dead)
            {
                melee.CooldownRemaining = MathF.Max(0f, melee.CooldownRemaining - delta);
            }
        }

        // Attacks resolved after cooldowns are updated so a 0 cooldown can fire the same step.
        foreach (var (attacker, _) in world.Query<MeleeAttack>())
        {
            if (!world.Has<Health>(attacker))
            {
                continue;
            }
            if (world.Get<Health>(attacker).Dead)
            {
                continue;
            }
            // A stunned attacker cannot attack.
            if (world.TryGet<Stunned>(attacker, out var selfStun) && selfStun.Remaining > 0f)
            {
                continue;
            }
            // Nature magic casters heal allies instead of attacking (see NatureMagicSystem).
            if (world.TryGet<AttackStyleComponent>(attacker, out var attackerStyle)
                && attackerStyle.Style == AttackStyle.Nature)
            {
                continue;
            }
            if (!world.TryGet<Aggro>(attacker, out var aggro) || aggro.Target == 0)
            {
                continue;
            }
            if (!world.Has<Position>(aggro.Target) || !world.Has<Health>(aggro.Target))
            {
                continue;
            }

            int victim = aggro.Target;
            ref var victimHealth = ref world.Get<Health>(victim);
            if (victimHealth.Dead)
            {
                continue;
            }

            var attackerPos = world.Get<Position>(attacker);
            var victimPos = world.Get<Position>(victim);
            var swing = world.Get<MeleeAttack>(attacker);
            if (Geometry.DistanceXZ(attackerPos, victimPos) > swing.Range)
            {
                continue;
            }
            if (swing.CooldownRemaining > 0f)
            {
                continue;
            }

            float damage = _rng.NextFloat(swing.DamageMin, swing.DamageMax);
            // Ranged damage rolls are rounded to whole points: readable numbers, stable tests.
            if (swing.DamageMax - swing.DamageMin >= 1f)
            {
                damage = MathF.Round(damage);
            }
            // Armor reduces incoming damage for entities that have a skills component.
            if (world.TryGet<Skills>(victim, out var victimSkills))
            {
                damage *= 1f - CharacterRules.DamageReduction(victimSkills);
            }
            damage = MathF.Max(1f, damage);

            victimHealth.Current -= damage;
            world.Get<MeleeAttack>(attacker).CooldownRemaining = swing.Cooldown;
            HitLanded?.Invoke(attacker, victim, damage);

            if (victimHealth.Current <= 0f)
            {
                victimHealth.Current = 0f;
                victimHealth.Dead = true;
                RewardKill(world, attacker, victim);
            }
            else
            {
                ApplyKnockbackAndStun(world, attacker, victim, victimHealth);
            }
        }

        foreach (var (entity, _) in world.Query<ExperienceReward>())
        {
            // Nothing to do here; reserved for future reward-on-collect systems.
            _ = entity;
        }
    }

    /// <summary>Pushes the victim away from the attacker and stuns it for a short time.</summary>
    private void ApplyKnockbackAndStun(EcsWorld world, int attacker, int victim, in Health victimHealth)
    {
        _ = victimHealth;
        var attackerPos = world.Get<Position>(attacker);
        var victimPos = world.Get<Position>(victim);
        float dx = victimPos.X - attackerPos.X;
        float dz = victimPos.Z - attackerPos.Z;
        float length = MathF.Sqrt(dx * dx + dz * dz);
        if (length < 0.0001f)
        {
            dx = 1f;
            dz = 0f;
            length = 1f;
        }
        float nx = dx / length;
        float nz = dz / length;

        world.Set(victim, new Stunned
        {
            KnockX = nx * KnockbackSpeed,
            KnockZ = nz * KnockbackSpeed,
            Remaining = StunDuration,
        });
    }

    private void RewardKill(EcsWorld world, int killer, int victim)
    {
        int reward = 0;
        if (world.TryGet<ExperienceReward>(victim, out var xp))
        {
            reward = xp.Amount;
        }

        if (world.Has<EnemyTag>(victim))
        {
            EnemyDied?.Invoke(victim, killer);
        }

        if (reward <= 0)
        {
            return;
        }

        // Party XP: every party member gains the experience (Dungeon Siege style party progression).
        foreach (var (member, _) in world.Query<PartyMember>())
        {
            if (!world.Has<Progression>(member) || (world.Has<Health>(member) && world.Get<Health>(member).Dead))
            {
                continue;
            }
            ref var progression = ref world.Get<Progression>(member);
            int levels = ProgressionRules.GrantExperience(ref progression, reward);
            for (int i = 0; i < levels; i++)
            {
                LevelGained?.Invoke(member, progression.Level);
            }
        }

        // Non-party entities (e.g. a lone killer in unit tests) still get credited.
        if (!world.Has<PartyMember>(killer) && world.Has<Progression>(killer))
        {
            ref var progression = ref world.Get<Progression>(killer);
            int levels = ProgressionRules.GrantExperience(ref progression, reward);
            for (int i = 0; i < levels; i++)
            {
                LevelGained?.Invoke(killer, progression.Level);
            }
        }
    }
}

/// <summary>
/// Applies knockback movement and counts down the stun timer. While stunned, the entity
/// cannot attack (CombatSystem skips it) and its steering velocity is ignored in favour of
/// the knockback.
/// </summary>
public sealed class StunSystem : ISystem
{
    /// <summary>Deceleration of the knockback, in m/s^2 (exponential).</summary>
    public float KnockbackDecay = 10f;

    public void Update(EcsWorld world, float delta)
    {
        foreach (var (entity, _) in world.Query<Stunned>())
        {
            if (!world.Has<Position>(entity))
            {
                continue;
            }
            ref var stun = ref world.Get<Stunned>(entity);
            if (stun.Remaining <= 0f)
            {
                // Keep the component but inert; remove it below when the knockback has decayed.
                continue;
            }

            // Move the victim along the knockback direction.
            ref var pos = ref world.Get<Position>(entity);
            pos.X += stun.KnockX * delta;
            pos.Z += stun.KnockZ * delta;

            float decay = MathF.Exp(-KnockbackDecay * delta);
            stun.KnockX *= decay;
            stun.KnockZ *= decay;
            stun.Remaining = MathF.Max(0f, stun.Remaining - delta);
        }
    }
}
