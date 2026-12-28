using System;
using System.Globalization;

namespace ArannaLike.Core;

/// <summary>
/// Global game-speed selector driven by the `§` key: cycles x1 -> x2 -> x3 -> x1.
/// Pure logic so it can be unit-tested without Godot; the presentation layer applies
/// <see cref="GameSpeed.Factor"/> to Engine.TimeScale (simulation, animations, effects).
/// </summary>
public sealed class GameSpeed
{
    /// <summary>Available speed multipliers, in cycle order.</summary>
    public static readonly float[] Multipliers = { 1f, 2f, 3f };

    private int _index;

    /// <summary>Current speed multiplier (1 = normal, 2 = x2, 3 = x3).</summary>
    public float Factor => Multipliers[_index];

    /// <summary>Current index in <see cref="Multipliers"/> (0 = normal).</summary>
    public int Index => _index;

    /// <summary>Human label, e.g. "x1", "x2", "x3".</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture, $"x{Multipliers[_index]:0.##}");

    /// <summary>Advances to the next speed step, wrapping back to x1 after x3.</summary>
    public float Next()
    {
        _index = (_index + 1) % Multipliers.Length;
        return Factor;
    }

    public void Reset() => _index = 0;
}

/// <summary>Process-wide current game speed (set by Main on the § key).</summary>
public static class GameSpeedStore
{
    public static GameSpeed Speed { get; } = new();

    public static float Factor => Speed.Factor;
}
