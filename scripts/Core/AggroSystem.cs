using System;

namespace ArannaLike.Core;

/// <summary>
/// Acquires and validates combat targets, and steers toward them.
/// Enemy AI and companion AI both go through <see cref="Aggro"/> so a single
/// system owns target selection (easy to tune, easy to test).
/// </summary>
public sealed class AggroSystem : ISystem
{
    private readonly bool _sideAware;

    /// <summary>
    /// When true, the player entity is excluded from AI steering: target selection still
    /// works (auto-target), but velocity is left to the player's manual movement input.
    /// </summary>
    public bool PlayerControlled { get; set; }

    /// <param name="sideAware">
    /// When true, an enemy only targets party members and a party member only
    /// targets enemies. With false, everything hostile picks the nearest anything.
    /// </param>
    public AggroSystem(bool sideAware = true) => _sideAware = sideAware;

    public void Update(EcsWorld world, float delta)
    {
        foreach (var (entity, aggro) in world.Query<Aggro>())
        {
            if (!world.Has<Position>(entity) || !world.Has<Health>(entity))
            {
                continue;
            }
            if (world.Get<Health>(entity).Dead)
            {
                continue;
            }

            ref var aggroRef = ref world.Get<Aggro>(entity);

            // Nature magic casters do not hunt enemies: they stay with the party and heal.
            if (world.TryGet<AttackStyleComponent>(entity, out var ownStyle)
                && ownStyle.Style == AttackStyle.Nature)
            {
                aggroRef.Target = 0;
                if (!(PlayerControlled && world.Has<PlayerTag>(entity)) && world.Has<Velocity>(entity))
                {
                    world.Get<Velocity>(entity).X = 0f;
                    world.Get<Velocity>(entity).Z = 0f;
                }
                continue;
            }

            if (!IsUsableTarget(world, entity, aggroRef))
            {
                aggroRef.Target = FindNearestTarget(world, entity, aggroRef);
            }

            if (aggroRef.Target == 0)
            {
                continue;
            }

            if (PlayerControlled && world.Has<PlayerTag>(entity))
            {
                continue;
            }

            // A stunned entity is knocked back and cannot act: don't steer it.
            if (world.TryGet<Stunned>(entity, out var stun) && stun.Remaining > 0f)
            {
                if (world.Has<Velocity>(entity))
                {
                    world.Get<Velocity>(entity).X = 0f;
                    world.Get<Velocity>(entity).Z = 0f;
                }
                continue;
            }

            SteerTowardTarget(world, entity, aggroRef.Target);
        }
    }

    private static void SteerTowardTarget(EcsWorld world, int entity, int target)
    {
        var selfPos = world.Get<Position>(entity);
        var targetPos = world.Get<Position>(target);

        float stopDistance = world.TryGet<MeleeAttack>(entity, out var attack) && attack.Range > 0f
            ? attack.Range * 0.8f
            : 1.2f;

        float distSq = Geometry.DistanceSquaredXZ(selfPos, targetPos);
        float dist = MathF.Sqrt(distSq);
        if (dist <= stopDistance || dist <= 0.0001f)
        {
            return;
        }

        float dx = (targetPos.X - selfPos.X) / dist;
        float dz = (targetPos.Z - selfPos.Z) / dist;
        float speed = world.TryGet<MoveSpeed>(entity, out var move) ? move.Value : 3f;

        if (world.Has<Velocity>(entity))
        {
            world.Get<Velocity>(entity).X = dx * speed;
            world.Get<Velocity>(entity).Z = dz * speed;
        }
        if (world.Has<Rotation>(entity))
        {
            world.Get<Rotation>(entity).Yaw = MathF.Atan2(dx, dz);
        }
    }

    private static bool IsUsableTarget(EcsWorld world, int self, Aggro aggro)
    {
        int target = aggro.Target;
        if (target == 0 || target == self)
        {
            return false;
        }
        if (!world.Has<Health>(target) || !world.Has<Position>(target))
        {
            return false;
        }
        if (world.Get<Health>(target).Dead)
        {
            return false;
        }
        var selfPos = world.Get<Position>(self);
        var targetPos = world.Get<Position>(target);
        float range = aggro.DetectionRange;
        return Geometry.DistanceSquared(selfPos, targetPos) <= range * range;
    }

    private int FindNearestTarget(EcsWorld world, int self, Aggro aggro)
    {
        if (aggro.DetectionRange <= 0f || !world.Has<Position>(self))
        {
            return 0;
        }

        bool selfIsEnemy = world.Has<EnemyTag>(self);
        bool selfIsParty = world.Has<PartyMember>(self);
        if (_sideAware && !selfIsEnemy && !selfIsParty)
        {
            return 0;
        }

        var selfPos = world.Get<Position>(self);
        float bestDistSq = aggro.DetectionRange * aggro.DetectionRange;
        int bestEntity = 0;

        if (selfIsEnemy)
        {
            // Enemies hunt party members first.
            bestEntity = Nearest(world, self, selfPos, ref bestDistSq, wantParty: true);
        }

        bool wantParty = selfIsEnemy;
        if (!selfIsEnemy)
        {
            bestEntity = Nearest(world, self, selfPos, ref bestDistSq, wantParty: false);
        }

        return bestEntity;
    }

    private static int Nearest(
        EcsWorld world,
        int self,
        in Position selfPos,
        ref float bestDistSq,
        bool wantParty)
    {
        int bestEntity = 0;

        if (wantParty)
        {
            foreach (var (candidate, _) in world.Query<PartyMember>())
            {
                Consider(world, self, selfPos, candidate, ref bestDistSq, ref bestEntity);
            }
        }
        else
        {
            foreach (var (candidate, _) in world.Query<EnemyTag>())
            {
                Consider(world, self, selfPos, candidate, ref bestDistSq, ref bestEntity);
            }
        }

        return bestEntity;
    }

    private static void Consider(
        EcsWorld world,
        int self,
        in Position selfPos,
        int candidate,
        ref float bestDistSq,
        ref int bestEntity)
    {
        if (candidate == self || !world.Has<Position>(candidate) || !world.Has<Health>(candidate))
        {
            return;
        }
        if (world.Get<Health>(candidate).Dead)
        {
            return;
        }
        float distSq = Geometry.DistanceSquaredXZ(selfPos, world.Get<Position>(candidate));
        if (distSq < bestDistSq)
        {
            bestDistSq = distSq;
            bestEntity = candidate;
        }
    }
}
