using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArannaLike.Core;

/// <summary>
/// Level description loaded from data/level.json. The map is a grid of 1 m tiles
/// (characters in the <see cref="Grid"/>), decorated with placed props and monster spawns.
/// </summary>
public sealed class LevelDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    /// <summary>Tile size in metres (the Kenney Nature Kit tiles are 1 m).</summary>
    [JsonPropertyName("tileSize")] public float TileSize { get; set; } = 1f;
    /// <summary>Rows of equal-length strings; the first row is the north edge (z = -height/2).</summary>
    [JsonPropertyName("grid")] public List<string> Grid { get; set; } = new();
    /// <summary>Extra props placed on top of the grid (non-blocking unless collide=true).</summary>
    [JsonPropertyName("props")] public List<PropPlacement> Props { get; set; } = new();
    /// <summary>Monster spawn points in grid coordinates.</summary>
    [JsonPropertyName("spawns")] public List<GridSpawn> Spawns { get; set; } = new();
    /// <summary>Player start in grid coordinates (col,row); default = first 'S' tile or centre.</summary>
    [JsonPropertyName("start")] public GridPoint? Start { get; set; }
    /// <summary>Waves of monsters: each wave is a list of monster ids.</summary>
    [JsonPropertyName("waves")] public List<List<string>> Waves { get; set; } = new();
    /// <summary>Tile character -> model base name in assets/models/nature.</summary>
    [JsonPropertyName("tiles")] public List<TileMapping> Tiles { get; set; } = new();
    /// <summary>Explicit terrain height per grid vertex (row-major, (width+1) x (height+1) values).
    /// When absent the terrain is generated procedurally (see <see cref="TerrainGenerator"/>).</summary>
    [JsonPropertyName("heightMap")] public List<float>? HeightMap { get; set; }
    /// <summary>Procedural terrain: horizontal noise scale (higher = more hills).</summary>
    [JsonPropertyName("terrainScale")] public float TerrainScale { get; set; } = 1f;
    /// <summary>Procedural terrain: maximum hill height in metres.</summary>
    [JsonPropertyName("terrainAmplitude")] public float TerrainAmplitude { get; set; } = TerrainGenerator.Amplitude;

    public int Width => Grid.Count == 0 ? 0 : Grid[0].Length;
    public int Height => Grid.Count;

    public char Tile(int col, int row) =>
        row < 0 || row >= Grid.Count || col < 0 || col >= Grid[row].Length ? '#' : Grid[row][col];

    public (float X, float Z) GridToWorld(float col, float row) => (
        (col - Width * 0.5f + 0.5f) * TileSize,
        (row - Height * 0.5f + 0.5f) * TileSize);

    public void Validate()
    {
        if (Grid.Count == 0)
        {
            throw new InvalidDataException("Level grid is empty.");
        }
        int width = Grid[0].Length;
        if (width == 0)
        {
            throw new InvalidDataException("Level grid has empty rows.");
        }
        for (int row = 0; row < Grid.Count; row++)
        {
            if (Grid[row].Length != width)
            {
                throw new InvalidDataException($"Level row {row} has length {Grid[row].Length}, expected {width}.");
            }
        }
        if (TileSize <= 0f)
        {
            throw new InvalidDataException("Level tileSize must be positive.");
        }
        if (Tiles.Count == 0)
        {
            throw new InvalidDataException("Level must define at least one tile mapping.");
        }
        foreach (var spawn in Spawns)
        {
            if (spawn.Col < 0 || spawn.Col >= width || spawn.Row < 0 || spawn.Row >= Grid.Count)
            {
                throw new InvalidDataException($"Spawn at ({spawn.Col},{spawn.Row}) is outside the grid.");
            }
        }
        if (Start != null && (Start.Col < 0 || Start.Col >= width || Start.Row < 0 || Start.Row >= Grid.Count))
        {
            throw new InvalidDataException("Level start is outside the grid.");
        }
    }
}

public sealed class TileMapping
{
    [JsonPropertyName("char")] public string Char { get; set; } = "";
    /// <summary>Model base name ("ground_grass") or "grass:ground_grass" for a random pick.</summary>
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    /// <summary>Optional list of alternative model names chosen at random per tile.</summary>
    [JsonPropertyName("models")] public List<string>? Models { get; set; }
    [JsonPropertyName("walkable")] public bool Walkable { get; set; } = true;
    /// <summary>0..1 probability of scattering a small prop on this tile.</summary>
    [JsonPropertyName("scatter")] public float Scatter { get; set; }
    [JsonPropertyName("scatterModels")] public List<string>? ScatterModels { get; set; }
    [JsonPropertyName("elevation")] public float Elevation { get; set; }
}

public sealed class PropPlacement
{
    [JsonPropertyName("model")] public string Model { get; set; } = "";
    [JsonPropertyName("col")] public float Col { get; set; }
    [JsonPropertyName("row")] public float Row { get; set; }
    [JsonPropertyName("yaw")] public float Yaw { get; set; }
    [JsonPropertyName("scale")] public float Scale { get; set; } = 1f;
    [JsonPropertyName("collide")] public bool Collide { get; set; }
}

public sealed class GridPoint
{
    [JsonPropertyName("col")] public int Col { get; set; }
    [JsonPropertyName("row")] public int Row { get; set; }
}

public sealed class GridSpawn
{
    [JsonPropertyName("monster")] public string Monster { get; set; } = "";
    [JsonPropertyName("col")] public int Col { get; set; }
    [JsonPropertyName("row")] public int Row { get; set; }
}

public static class LevelLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static LevelDefinition Parse(string json)
    {
        var level = JsonSerializer.Deserialize<LevelDefinition>(json, Options)
                    ?? throw new InvalidDataException("Level file is empty.");
        level.Validate();
        return level;
    }

    public static LevelDefinition Load(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Level file not found: {path}", path);
        }
        return Parse(File.ReadAllText(path));
    }
}
