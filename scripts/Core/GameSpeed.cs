using System;
using System.Globalization;

namespace ArannaLike.Core;

/// <summary>
/// Global game-speed selector driven by the `§` key: cycled through the +0 / +25 / +50 /
/// +75 / +100 % steps. Pure logic so it can be unit-tested without Godot; the presentation
/// layer applies <see cref="GameSpeedStore.Current"/> to the simulation, the animations
/// and the visual effects.
/// </summary>
public sealed class GameSpeed
{
    /// <summary>Available speed multipliers, in cycle order.</summary>
    public static readonly float[] Multipliers = { 1f, 1.25f, 1.5f, 1.75f, 2f };

    private int _index;

    /// <summary>Current speed multiplier (1 = normal, 2 = +100 %).</summary>
    public float Factor => Multipliers[_index];

    /// <summary>Current index in <see cref="Multipliers"/> (0 = normal).</summary>
    public int Index => _index;

    /// <summary>Human label, e.g. "x1.00".</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture, $"x{Multipliers[_index]:0.00}");

    /// <summary>Advances to the next speed step, wrapping back to normal after +100 %.</summary>
    public float Next()
    {
        _index = (_index + 1) % Multipliers.Length;
        return Factor;
    }

    public void Reset() => _index = 0;

    /// <summary>Formats a speed multiplier as a percentage increase ("+25 %", "+100 %").</summary>
    public static string PercentLabel(float factor)
    {
        int percent = (int)MathF.Round((factor - 1f) * 100f);
        return percent <= 0 ? "normal" : $"+{percent} %";
    }
}

/// <summary>Process-wide current game speed (set by Main on the § key).</summary>
public static class GameSpeedStore
{
    public static GameSpeed Speed { get; } = new();

    public static float Factor => Speed.Factor;
}
