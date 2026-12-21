using System;

namespace ArannaLike.Core;

/// <summary>Deterministic RNG shared by all systems (no UnityEngine/Godot randomness in Core).</summary>
public sealed class Rng
{
    private ulong _state;

    public Rng(ulong seed) => _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

    /// <summary>xorshift64* — fast, deterministic, good enough for gameplay rolls.</summary>
    public ulong NextULong()
    {
        ulong x = _state;
        x ^= x >> 12;
        x ^= x << 25;
        x ^= x >> 27;
        _state = x;
        return x * 0x2545F4914F6CDD1DUL;
    }

    /// <summary>Uniform double in [0, 1).</summary>
    public double NextDouble() => (NextULong() >> 11) * (1.0 / 9007199254740992.0);

    /// <summary>Uniform int in [minInclusive, maxExclusive).</summary>
    public int NextInt(int minInclusive, int maxExclusive)
    {
        if (maxExclusive <= minInclusive)
        {
            return minInclusive;
        }
        return minInclusive + (int)(NextULong() % (ulong)(maxExclusive - minInclusive));
    }

    /// <summary>Uniform float in [min, max).</summary>
    public float NextFloat(float min, float maxinclusive) =>
        min + (float)NextDouble() * (maxinclusive - min);
}

/// <summary>Common maths helpers on axis-aligned data (pure C#).</summary>
public static class Geometry
{
    public static float DistanceSquared(Position a, Position b)
    {
        float dx = a.X - b.X;
        float dy = a.Y - b.Y;
        float dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    public static float DistanceSquaredXZ(Position a, Position b)
    {
        float dx = a.X - b.X;
        float dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    public static float Distance(Position a, Position b) => MathF.Sqrt(DistanceSquared(a, b));

    public static float DistanceXZ(Position a, Position b) => MathF.Sqrt(DistanceSquaredXZ(a, b));
}

/// <summary>Linear stat growth for M0; replaced by curve assets later.</summary>
public static class ProgressionRules
{
    public const int MaxLevel = 50;

    /// <summary>Experience required to go from <paramref name="level"/> to level+1.</summary>
    public static int ExperienceForLevel(int level) => 50 + (level - 1) * 50;

    /// <summary>Adds experience and levels up as many times as possible. Returns levels gained.</summary>
    public static int GrantExperience(ref Progression progression, int amount)
    {
        if (amount <= 0)
        {
            return 0;
        }
        progression.Experience += amount;
        int gained = 0;
        while (progression.Level < MaxLevel && progression.Experience >= progression.ExperienceToNext)
        {
            progression.Experience -= progression.ExperienceToNext;
            progression.Level++;
            progression.ExperienceToNext = ExperienceForLevel(progression.Level);
            progression.UnspentAttributePoints++;
            progression.UnspentSkillPoints++;
            gained++;
        }
        return gained;
    }

    public static Progression NewProgression() => new()
    {
        Level = 1,
        Experience = 0,
        ExperienceToNext = ExperienceForLevel(1),
    };
}
