using System;

namespace ArannaLike.Core;

/// <summary>
/// Nature magic style: instead of attacking enemies, a Nature caster periodically casts a
/// regeneration spell on the most injured living party member within range (including
/// itself). The spell heals over time (<see cref="Regeneration"/>). The cast uses the same
/// cooldown timer as attacks (<see cref="MeleeAttack.CooldownRemaining"/>).
/// </summary>
public sealed class NatureMagicSystem : ISystem
{
    /// <summary>Raised when a regeneration spell is cast: (caster, target, health per second).</summary>
    public event Action<int, int, float>? RegenerationCast;

    public void Update(EcsWorld world, float delta)
    {
        // Tick existing regeneration effects first.
        foreach (var (entity, _) in world.Query<Regeneration>())
        {
            ref var regen = ref world.Get<Regeneration>(entity);
            if (regen.Remaining <= 0f)
            {
                world.Remove<Regeneration>(entity);
                continue;
            }
            if (world.TryGet<Health>(entity, out var health) && !health.Dead)
            {
                float heal = regen.PerSecond * delta;
                if (health.Current < health.Max)
                {
                    health.Current = MathF.Min(health.Max, health.Current + heal);
                    world.Set(entity, health);
                }
            }
            regen.Remaining = MathF.Max(0f, regen.Remaining - delta);
            if (regen.Remaining <= 0f)
            {
                world.Remove<Regeneration>(entity);
            }
        }

        // Cast a new regeneration spell when a Nature caster's cooldown is ready.
        foreach (var (caster, _) in world.Query<MeleeAttack>())
        {
            if (!world.Has<AttackStyleComponent>(caster) || world.Get<AttackStyleComponent>(caster).Style != AttackStyle.Nature)
            {
                continue;
            }
            if (!world.Has<Health>(caster) || world.Get<Health>(caster).Dead || !world.Has<Position>(caster))
            {
                continue;
            }
            if (world.TryGet<Stunned>(caster, out var stun) && stun.Remaining > 0f)
            {
                continue;
            }
            var attack = world.Get<MeleeAttack>(caster);
            if (attack.CooldownRemaining > 0f)
            {
                continue;
            }
            if (!world.TryGet<Attributes>(caster, out var attributes) || !world.TryGet<Skills>(caster, out var skills))
            {
                continue;
            }

            int target = FindMostInjuredAlly(world, caster, attack.Range);
            if (target == 0)
            {
                continue;
            }

            float perSecond = CharacterRules.RegenerationPerSecond(attributes, skills);
            world.Set(target, new Regeneration { PerSecond = perSecond, Remaining = CharacterRules.RegenerationDuration });
            world.Get<MeleeAttack>(caster).CooldownRemaining = attack.Cooldown;
            RegenerationCast?.Invoke(caster, target, perSecond);
        }
    }

    /// <summary>Most injured living party member within <paramref name="range"/> (caster included).</summary>
    private static int FindMostInjuredAlly(EcsWorld world, int caster, float range)
    {
        var casterPos = world.Get<Position>(caster);
        float rangeSq = range * range;
        int best = 0;
        float worstMissing = 0.001f;
        foreach (var (candidate, _) in world.Query<PartyMember>())
        {
            if (!world.Has<Health>(candidate) || !world.Has<Position>(candidate))
            {
                continue;
            }
            var health = world.Get<Health>(candidate);
            if (health.Dead || health.Current >= health.Max)
            {
                continue;
            }
            if (Geometry.DistanceSquaredXZ(casterPos, world.Get<Position>(candidate)) > rangeSq)
            {
                continue;
            }
            float missingFraction = (health.Max - health.Current) / MathF.Max(1f, health.Max);
            if (missingFraction > worstMissing)
            {
                worstMissing = missingFraction;
                best = candidate;
            }
        }
        return best;
    }
}
