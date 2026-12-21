using System;
using System.Collections.Generic;

namespace ArannaLike.Core;

/// <summary>
/// Companion follow AI: party members keep formation behind the leader and
/// only fight when the leader engages (party sticks together, Dungeon Siege-style).
/// </summary>
public sealed class PartyFollowSystem : ISystem
{
    public float FollowDistance = 2.2f;
    public float SlotSpacing = 1.6f;

    public void Update(EcsWorld world, float delta)
    {
        int leader = FindLeader(world);
        if (leader == 0)
        {
            return;
        }

        var leaderPos = world.Get<Position>(leader);
        float leaderYaw = world.Has<Rotation>(leader) ? world.Get<Rotation>(leader).Yaw : 0f;
        float leaderSpeed = world.TryGet<MoveSpeed>(leader, out var lm) ? lm.Value : 4.5f;

        foreach (var (entity, member) in world.Query<PartyMember>())
        {
            if (entity == leader)
            {
                continue;
            }
            if (!world.Has<Position>(entity) || !world.Has<Velocity>(entity))
            {
                continue;
            }
            if (world.Has<Health>(entity) && world.Get<Health>(entity).Dead)
            {
                continue;
            }
            if (!world.Has<Aggro>(entity))
            {
                continue;
            }

            ref var aggro = ref world.Get<Aggro>(entity);
            bool engaged = aggro.Target != 0
                && world.Has<Health>(aggro.Target)
                && !world.Get<Health>(aggro.Target).Dead;
            if (engaged)
            {
                // AggroSystem already steered this entity toward its target.
                continue;
            }

            var selfPos = world.Get<Position>(entity);
            float offset = FollowDistance + SlotSpacing * member.Slot;
            float targetX = leaderPos.X - MathF.Sin(leaderYaw) * offset;
            float targetZ = leaderPos.Z - MathF.Cos(leaderYaw) * offset;

            float dx = targetX - selfPos.X;
            float dz = targetZ - selfPos.Z;
            float dist = MathF.Sqrt(dx * dx + dz * dz);

            if (dist > 0.35f)
            {
                // Catch up faster when far behind, otherwise match the leader's pace.
                float speedToUse = dist > 3f ? leaderSpeed * 1.35f : leaderSpeed;
                world.Get<Velocity>(entity).X = dx / dist * speedToUse;
                world.Get<Velocity>(entity).Z = dz / dist * speedToUse;
                if (world.Has<Rotation>(entity))
                {
                    world.Get<Rotation>(entity).Yaw = MathF.Atan2(dx, dz);
                }
            }
            else
            {
                world.Get<Velocity>(entity).X = 0f;
                world.Get<Velocity>(entity).Z = 0f;
            }
        }
    }

    private static int FindLeader(EcsWorld world)
    {
        foreach (var (entity, _) in world.Query<PlayerTag>())
        {
            if (world.Has<Position>(entity) && world.Has<Health>(entity))
            {
                return entity;
            }
        }
        return 0;
    }
}

/// <summary>Applies velocity to position. Collision is resolved by the presentation layer.</summary>
public sealed class MovementSystem : ISystem
{
    public void Update(EcsWorld world, float delta)
    {
        foreach (var (entity, velocity) in world.Query<Velocity>())
        {
            if (!world.Has<Position>(entity))
            {
                continue;
            }
            if (world.Has<Health>(entity) && world.Get<Health>(entity).Dead)
            {
                continue;
            }
            ref var pos = ref world.Get<Position>(entity);
            pos.X += velocity.X * delta;
            pos.Z += velocity.Z * delta;
        }
    }
}

/// <summary>Removes dead entities once the presentation layer had time to show the death.</summary>
public sealed class DeathCleanupSystem : ISystem
{
    /// <summary>Seconds a corpse stays in the world before its entity is destroyed.</summary>
    public float CorpseLifetime = 0.05f;

    private readonly Dictionary<int, float> _deadFor = new();

    public event Action<int>? EntityRemoved;

    public void Update(EcsWorld world, float delta)
    {
        var toRemove = new List<int>();
        foreach (var (entity, health) in world.Query<Health>())
        {
            if (!health.Dead || world.Has<PlayerTag>(entity))
            {
                continue;
            }
            _deadFor.TryGetValue(entity, out float elapsed);
            elapsed += delta;
            _deadFor[entity] = elapsed;
            if (elapsed >= CorpseLifetime)
            {
                toRemove.Add(entity);
            }
        }

        foreach (int entity in toRemove)
        {
            _deadFor.Remove(entity);
            world.DestroyEntity(entity);
            EntityRemoved?.Invoke(entity);
        }
    }
}
