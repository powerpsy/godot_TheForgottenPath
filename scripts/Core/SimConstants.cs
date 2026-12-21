namespace ArannaLike.Core;

/// <summary>
/// Shared timing values for the simulation. Systems take a delta in seconds.
/// Fixed step keeps combat maths stable at low frame rates.
/// </summary>
public static class SimConstants
{
    /// <summary>Simulation step (seconds). Systems are called at most once per step.</summary>
    public const float FixedStep = 1f / 60f;

    /// <summary>Max sub-steps per frame, so a long stall does not spiral.</summary>
    public const int MaxSubSteps = 4;
}
