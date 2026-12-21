using System;
using System.Runtime.CompilerServices;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Caches the generated <see cref="Heightfield"/> of a level (the procedural noise is
/// deterministic, so a level always produces the same terrain), shared by the builder
/// (mesh/collision) and the game loop (ground snapping of entities).
/// </summary>
public static class TerrainCache
{
    private static readonly ConditionalWeakTable<LevelDefinition, Heightfield> Cache = new();

    public static Heightfield Get(LevelDefinition level)
    {
        if (Cache.TryGetValue(level, out var field))
        {
            return field;
        }
        field = TerrainGenerator.Build(level);
        Cache.Add(level, field);
        return field;
    }
}
