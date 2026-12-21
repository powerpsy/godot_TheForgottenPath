using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>Common visual contract for every entity presentation (hero, monster).</summary>
public interface IEntityVisual
{
    int EntityId { get; }
    void Sync(in Position position, float yaw, float currentHealth, float maxHealth, bool dead, bool moving, bool attacking, bool dashing, float delta, float speed = 0f);
    void FlashHit();
    void SetAttackStyle(AttackStyle style);
}
