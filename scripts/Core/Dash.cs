using System;

namespace ArannaLike.Core;

/// <summary>
/// Dash ability state. A dash is a short burst of high speed in the direction the
/// character is moving (or facing), with a cooldown before it can be used again.
/// </summary>
public struct DashState : IComponent
{
    /// <summary>Seconds of boost remaining (0 = not dashing).</summary>
    public float BoostRemaining;

    /// <summary>Seconds until the next dash is allowed (0 = ready).</summary>
    public float CooldownRemaining;

    /// <summary>Direction of the current dash on XZ (unit length).</summary>
    public float DirX;
    public float DirZ;
}

public static class DashRules
{
    /// <summary>Duration of the speed burst in seconds.</summary>
    public const float BoostDuration = 0.312f; // ~30% longer than the original 0.24 s

    /// <summary>Multiplier applied to normal movement speed while dashing.</summary>
    public const float SpeedMultiplier = 3.8f;

    /// <summary>Seconds before the dash can be used again.</summary>
    public const float Cooldown = 2.5f;

    /// <summary>Length of the Roll animation clip (seconds) played during a dash.</summary>
    public const float RollClipDuration = 1.47f;

    /// <summary>Ground speed (m/s) of the Roll clip at the reference model scale (Peasant 1.16).</summary>
    public const float RollClipGroundSpeed = 5.1f;

    /// <summary>Model scale at which <see cref="RollClipGroundSpeed"/> was measured.</summary>
    public const float RollReferenceScale = 1.16f;

    /// <summary>Ground speed (m/s) of the Roll clip for a character at <paramref name="modelScale"/>.</summary>
    public static float RollSpeed(float modelScale) => RollClipGroundSpeed * modelScale / RollReferenceScale;

    /// <summary>Distance covered by one full Roll clip (its ground speed times its length).</summary>
    public static float RollDistance(float modelScale) => RollSpeed(modelScale) * RollClipDuration;

    /// <summary>Playback speed of the Roll clip squeezed into the dash duration.</summary>
    public static float RollPlaybackSpeed => RollClipDuration / BoostDuration;

    /// <summary>Dash travel speed so one full Roll clip plays without sliding on the ground.</summary>
    public static float DashSpeed(float modelScale) => RollSpeed(modelScale) * RollPlaybackSpeed;

    /// <summary>Legacy speed-based distance estimate (kept for the tests / HUD).</summary>
    public static float Distance(float baseSpeed) => BoostDuration * baseSpeed * SpeedMultiplier;
}

/// <summary>Counts down dash boost and cooldown each simulation step.</summary>
public sealed class DashSystem : ISystem
{
    public void Update(EcsWorld world, float delta)
    {
        foreach (var (entity, _) in world.Query<DashState>())
        {
            ref var dash = ref world.Get<DashState>(entity);
            if (dash.BoostRemaining > 0f)
            {
                dash.BoostRemaining = MathF.Max(0f, dash.BoostRemaining - delta);
            }
            if (dash.CooldownRemaining > 0f)
            {
                dash.CooldownRemaining = MathF.Max(0f, dash.CooldownRemaining - delta);
            }
        }
    }
}
