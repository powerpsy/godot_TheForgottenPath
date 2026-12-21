using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Builds the arena from CC0 Kenney models. Layout coordinates are in metres and
/// independent from the ECS (the ECS only knows the bounds in content.json).
/// </summary>
public static class ArenaBuilder
{
    private const string ArenaModels = "res://assets/models/arena/";
    private const string TownModels = "res://assets/models/town/";

    /// <summary>Places the decorative model at <paramref name="position"/> with optional yaw in degrees.</summary>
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

    /// <summary>Builds the static scenery. Colliders are boxes independent from the visual meshes.</summary>
    public static void Build(Node3D root, ArenaDefinition arena, Action<Vector3, Vector3> addCollider)
    {
        float half = arena.Size * 0.5f;

        // Ground: a big stone tile grid from the Kenney arena kit, plus a collision plane.
        AddGround(root, arena.Size);

        // Border walls (visual) and blocking colliders around the arena.
        for (int i = -2; i <= 2; i++)
        {
            float offset = i * 8f;
            Place(root, ArenaModels + "wall.glb", new Vector3(offset, 0f, -half), 0f);
            Place(root, ArenaModels + "wall.glb", new Vector3(offset, 0f, half), 180f);
            Place(root, ArenaModels + "wall.glb", new Vector3(-half, 0f, offset), 90f);
            Place(root, ArenaModels + "wall.glb", new Vector3(half, 0f, offset), -90f);
        }
        addCollider(new Vector3(0f, arena.WallHeight * 0.5f, -half), new Vector3(arena.Size, arena.WallHeight, 0.8f));
        addCollider(new Vector3(0f, arena.WallHeight * 0.5f, half), new Vector3(arena.Size, arena.WallHeight, 0.8f));
        addCollider(new Vector3(-half, arena.WallHeight * 0.5f, 0f), new Vector3(0.8f, arena.WallHeight, arena.Size));
        addCollider(new Vector3(half, arena.WallHeight * 0.5f, 0f), new Vector3(0.8f, arena.WallHeight, arena.Size));

        // Columns with colliders, spread inside the arena.
        foreach (var column in ColumnPositions)
        {
            Place(root, ArenaModels + "column.glb", column, 0f, 1.1f);
            addCollider(column + new Vector3(0f, 1.6f, 0f), new Vector3(1.1f, 3.2f, 1.1f));
        }

        // Scenery (non-blocking).
        Place(root, ArenaModels + "statue.glb", new Vector3(0f, 0f, -half + 3f), 180f, 1.2f);
        Place(root, ArenaModels + "tree.glb", new Vector3(-half + 3f, 0f, half - 4f), 0f, 1.2f);
        Place(root, ArenaModels + "tree.glb", new Vector3(half - 3f, 0f, -half + 5f), 40f, 1.1f);
        Place(root, ArenaModels + "weapon-rack.glb", new Vector3(half - 4f, 0f, half - 3f), -90f);
        Place(root, ArenaModels + "banner.glb", new Vector3(-4f, 0f, -half + 1.5f), 0f);
        Place(root, ArenaModels + "banner.glb", new Vector3(4f, 0f, -half + 1.5f), 0f);
        Place(root, ArenaModels + "bricks.glb", new Vector3(-half + 4f, 0f, -4f), 90f);
        Place(root, ArenaModels + "bricks.glb", new Vector3(half - 4f, 0f, 6f), -90f);
        Place(root, ArenaModels + "trophy.glb", new Vector3(3f, 0f, 1.5f), 0f);

        // Town-kit trees and rocks outside the walls for silhouette variety.
        Place(root, TownModels + "tree-high.glb", new Vector3(-half - 4f, 0f, -6f), 20f, 1.4f);
        Place(root, TownModels + "tree.glb", new Vector3(half + 5f, 0f, 4f), 70f, 1.3f);
        Place(root, TownModels + "rock-large.glb", new Vector3(-half - 2f, 0f, 8f), 30f, 1.2f);
        Place(root, TownModels + "rock-small.glb", new Vector3(half + 2f, 0f, -8f), 15f);
        Place(root, TownModels + "lantern.glb", new Vector3(-3.2f, 0f, -half + 2.2f), 0f);
        Place(root, TownModels + "lantern.glb", new Vector3(3.2f, 0f, -half + 2.2f), 0f);
    }

    private static readonly Vector3[] ColumnPositions =
    {
        new(-7f, 0f, 7f),
        new(7f, 0f, -5f),
        new(3f, 0f, 9f),
        new(-9f, 0f, -6f),
    };

    public static Vector3[] Pillars => ColumnPositions;

    private static void AddGround(Node3D root, float size)
    {
        var floorMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.22f, 0.24f, 0.2f),
            Roughness = 0.95f,
        };
        // A plane for gameplay readability, textured tile details on top from the arena kit.
        var plane = new MeshInstance3D
        {
            Name = "Ground",
            Mesh = new PlaneMesh { Size = new Vector2(size, size), SubdivideWidth = 1, SubdivideDepth = 1 },
            MaterialOverride = floorMaterial,
        };
        root.AddChild(plane);

        // Decorative floor tiles: one GLB every 4 m, only the first ring to keep node count low.
        const float step = 4f;
        int count = (int)(size / step);
        for (int x = 0; x < count; x++)
        {
            for (int z = 0; z < count; z++)
            {
                if (x % 2 == 0 && z % 2 == 0)
                {
                    Place(root, ArenaModels + "floor-detail.glb",
                        new Vector3(-size * 0.5f + step * (x + 0.5f), 0.01f, -size * 0.5f + step * (z + 0.5f)), 0f);
                }
            }
        }
    }
}
