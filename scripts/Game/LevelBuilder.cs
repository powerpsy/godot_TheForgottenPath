using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Builds the campaign map from a level file (data/level.json): a grid of CC0 Kenney
/// Nature Kit tiles (grass, paths, river, bridge), scatter props (trees, bushes, flowers),
/// fences around fields, and monster spawn points. Coordinates are in metres; tiles are
/// <see cref="LevelDefinition.TileSize"/> wide (1 m).
/// </summary>
public static class LevelBuilder
{
    private const string NatureModels = "res://assets/models/nature/";
    private static readonly Random ScatterRng = new(12345);

    /// <summary>
    /// Decor is enlarged relative to the 1 m tiles so trees, bushes and fences read well
    /// against ~1.8 m characters (the Nature Kit props are only ~1.7-2.4 m tall).
    /// </summary>
    private const float DecorScale = 1.8f;

    /// <summary>
    /// The Nature Kit ships a cyan "grass" colour; recolour it to a meadow green so the
    /// campaign reads as pastures and fields. Cached by instance material.
    /// </summary>
    private static readonly Dictionary<string, Color> MaterialRecolor = new()
    {
        ["grass"] = new Color(0.36f, 0.62f, 0.26f),
        ["leafsGreen"] = new Color(0.22f, 0.48f, 0.20f),
    };

    private static void Recolor(Node node)
    {
        if (node is MeshInstance3D mesh && mesh.Mesh != null)
        {
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                var material = mesh.GetActiveMaterial(i);
                if (material is not StandardMaterial3D standard)
                {
                    continue;
                }
                if (MaterialRecolor.TryGetValue(standard.ResourceName, out var color))
                {
                    var copy = (StandardMaterial3D)standard.Duplicate();
                    copy.AlbedoColor = color;
                    copy.Metallic = 0f;
                    copy.Roughness = 0.95f;
                    mesh.SetSurfaceOverrideMaterial(i, copy);
                }
            }
        }
        foreach (var child in node.GetChildren())
        {
            Recolor(child);
        }
    }

    public static Node3D? Place(Node3D parent, string resourcePath, Vector3 position, float yawDegrees = 0f, float scale = 1f)
    {
        if (!ResourceLoader.Exists(resourcePath))
        {
            return null;
        }
        var scene = GD.Load<PackedScene>(resourcePath);
        var instance = scene.Instantiate<Node3D>();
        instance.Position = position;
        instance.RotationDegrees = new Vector3(0f, yawDegrees, 0f);
        instance.Scale = Vector3.One * scale;
        parent.AddChild(instance);
        return instance;
    }

    public static string ModelPath(string baseName) => NatureModels + baseName + ".glb";

    /// <summary>World position of the centre of a tile.</summary>
    public static Vector3 TileCenter(LevelDefinition level, float col, float row)
    {
        var (x, z) = level.GridToWorld(col, row);
        return new Vector3(x, 0f, z);
    }

    /// <summary>Builds the whole level under <paramref name="root"/>. Returns the world start position.</summary>
    public static Vector3 Build(Node3D root, LevelDefinition level, Action<Vector3, Vector3> addCollider)
    {
        var modelCache = new Dictionary<string, PackedScene>();
        PackedScene Load(string baseName)
        {
            if (!modelCache.TryGetValue(baseName, out var scene))
            {
                var path = ModelPath(baseName);
                scene = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path) : null!;
                modelCache[baseName] = scene;
            }
            return scene;
        }

        var tileByChar = new Dictionary<char, TileMapping>();
        foreach (var mapping in level.Tiles)
        {
            if (!string.IsNullOrEmpty(mapping.Char))
            {
                tileByChar[mapping.Char[0]] = mapping;
            }
        }

        // First pass: ground tiles (one tile per grid cell, plus scatter props).
        var tilesRoot = new Node3D { Name = "Tiles" };
        root.AddChild(tilesRoot);
        for (int row = 0; row < level.Height; row++)
        {
            for (int col = 0; col < level.Width; col++)
            {
                char ch = level.Tile(col, row);
                if (!tileByChar.TryGetValue(ch, out var mapping))
                {
                    mapping = tileByChar.TryGetValue('.', out var fallback) ? fallback : level.Tiles[0];
                }

                string modelName = PickModel(mapping);
                var scene = Load(modelName);
                var pos = TileCenter(level, col, row);
                float yaw = TileYaw(level, col, row, ch, tileByChar);
                if (scene != null)
                {
                    var instance = scene.Instantiate<Node3D>();
                    instance.Position = pos + new Vector3(0f, mapping.Elevation, 0f);
                    instance.RotationDegrees = new Vector3(0f, yaw, 0f);
                    tilesRoot.AddChild(instance);
                    Recolor(instance);
                }

                // A tile that is not walkable blocks movement (river water).
                if (!mapping.Walkable)
                {
                    addCollider(pos + new Vector3(0f, 0.5f, 0f), new Vector3(level.TileSize, 1f, level.TileSize));
                }

                // Scatter small props on top of grass/fields.
                if (mapping.Scatter > 0f && mapping.ScatterModels is { Count: > 0 } && ScatterRng.NextDouble() < mapping.Scatter)
                {
                    string scatterName = mapping.ScatterModels[ScatterRng.Next(mapping.ScatterModels.Count)];
                    var scatterScene = string.IsNullOrEmpty(scatterName) ? null : Load(scatterName);
                    if (scatterScene != null)
                    {
                        var prop = scatterScene.Instantiate<Node3D>();
                        float ox = (float)(ScatterRng.NextDouble() - 0.5) * level.TileSize * 0.5f;
                        float oz = (float)(ScatterRng.NextDouble() - 0.5) * level.TileSize * 0.5f;
                        prop.Position = pos + new Vector3(ox, 0f, oz);
                        prop.RotationDegrees = new Vector3(0f, (float)(ScatterRng.NextDouble() * 360.0), 0f);
                        float s = (0.85f + (float)ScatterRng.NextDouble() * 0.4f) * DecorScale;
                        prop.Scale = Vector3.One * s;
                        tilesRoot.AddChild(prop);
                        Recolor(prop);
                    }
                }
            }
        }

        // Fences around fields: every 'f' tile that borders a non-field tile gets a fence piece
        // on that side (a fence segment per side, rotated accordingly).
        var propsRoot = new Node3D { Name = "Props" };
        root.AddChild(propsRoot);
        var fenceScene = Load("fence_simple");
        if (fenceScene != null)
        {
            for (int row = 0; row < level.Height; row++)
            {
                for (int col = 0; col < level.Width; col++)
                {
                    if (level.Tile(col, row) != 'f')
                    {
                        continue;
                    }
                    var pos = TileCenter(level, col, row);
                    void AddFenceIfBorder(int dc, int dr, float yaw)
                    {
                        char neighbour = level.Tile(col + dc, row + dr);
                        if (neighbour != 'f' && neighbour != 'C' && neighbour != 'F' && neighbour != 'P' && neighbour != 'S')
                        {
                            var fence = fenceScene.Instantiate<Node3D>();
                            fence.Position = pos + new Vector3(dc * level.TileSize * 0.5f, 0f, dr * level.TileSize * 0.5f);
                            fence.RotationDegrees = new Vector3(0f, yaw, 0f);
                            fence.Scale = Vector3.One * DecorScale;
                            propsRoot.AddChild(fence);
                            Recolor(fence);
                        }
                    }
                    AddFenceIfBorder(0, -1, 0f);
                    AddFenceIfBorder(0, 1, 180f);
                    AddFenceIfBorder(-1, 0, 90f);
                    AddFenceIfBorder(1, 0, -90f);
                }
            }
        }

        // Explicit props from the level file.
        foreach (var placement in level.Props)
        {
            var scene = Load(placement.Model);
            if (scene == null)
            {
                continue;
            }
            var instance = scene.Instantiate<Node3D>();
            var pos = TileCenter(level, placement.Col - 0.5f, placement.Row - 0.5f);
            instance.Position = pos;
            instance.RotationDegrees = new Vector3(0f, placement.Yaw, 0f);
            instance.Scale = Vector3.One * placement.Scale * DecorScale;
            propsRoot.AddChild(instance);
            Recolor(instance);
            if (placement.Collide)
            {
                addCollider(pos + new Vector3(0f, 0.8f, 0f), new Vector3(level.TileSize, 1.6f, level.TileSize));
            }
        }

        // Map border: invisible walls so the party cannot walk out of the level.
        float halfW = level.Width * level.TileSize * 0.5f;
        float halfH = level.Height * level.TileSize * 0.5f;
        addCollider(new Vector3(0f, 1f, -halfH), new Vector3(level.Width * level.TileSize, 2f, 1f));
        addCollider(new Vector3(0f, 1f, halfH), new Vector3(level.Width * level.TileSize, 2f, 1f));
        addCollider(new Vector3(-halfW, 1f, 0f), new Vector3(1f, 2f, level.Height * level.TileSize));
        addCollider(new Vector3(halfW, 1f, 0f), new Vector3(1f, 2f, level.Height * level.TileSize));

        // Start position.
        return StartPosition(level);
    }

    public static Vector3 StartPosition(LevelDefinition level)
    {
        if (level.Start != null)
        {
            return TileCenter(level, level.Start.Col, level.Start.Row);
        }
        for (int row = 0; row < level.Height; row++)
        {
            for (int col = 0; col < level.Width; col++)
            {
                if (level.Tile(col, row) == 'S')
                {
                    return TileCenter(level, col, row);
                }
            }
        }
        return TileCenter(level, level.Width * 0.5f - 0.5f, level.Height * 0.5f - 0.5f);
    }

    private static string PickModel(TileMapping mapping)
    {
        if (mapping.Models is { Count: > 0 })
        {
            return mapping.Models[ScatterRng.Next(mapping.Models.Count)];
        }
        return mapping.Model;
    }

    /// <summary>
    /// Chooses the tile rotation so paths and the river connect to their neighbours:
    /// straight / corner / cross / end variants of the Nature Kit. Falls back to the mapped
    /// model when a special variant is not present.
    /// </summary>
    private static float TileYaw(LevelDefinition level, int col, int row, char ch, Dictionary<char, TileMapping> tiles)
    {
        if (ch != 'P' && ch != '~')
        {
            return 0f;
        }
        bool north = SameChannel(level, col, row - 1, ch);
        bool south = SameChannel(level, col, row + 1, ch);
        bool west = SameChannel(level, col - 1, row, ch);
        bool east = SameChannel(level, col + 1, row, ch);
        // The straight tiles run north-south by default (yaw 0); a yaw of 90 makes them east-west.
        bool vertical = north || south;
        bool horizontal = west || east;
        if (vertical && !horizontal)
        {
            return 0f;
        }
        if (horizontal && !vertical)
        {
            return 90f;
        }
        if (vertical && horizontal)
        {
            return 0f; // cross: straight tiles are acceptable at this scale
        }
        return 0f;
    }

    private static bool SameChannel(LevelDefinition level, int col, int row, char ch)
    {
        char other = level.Tile(col, row);
        return other == ch || (ch == '~' && other == '=');
    }
}
