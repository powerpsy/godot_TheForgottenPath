using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Builds the campaign map from a level file (data/level.json) as a true 3D terrain:
/// a height-field mesh (rolling hills and valleys, see <see cref="TerrainGenerator"/>)
/// colored per tile type, with scatter props, fences, explicit props and spawn points
/// all placed on the ground surface. Coordinates are in metres; tiles are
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

    /// <summary>Tile colour palette for the procedural terrain mesh (per tile character).</summary>
    private static readonly Dictionary<char, Color> TerrainColors = new()
    {
        ['.'] = new Color(0.42f, 0.62f, 0.32f),
        ['T'] = new Color(0.27f, 0.48f, 0.24f),
        ['P'] = new Color(0.76f, 0.66f, 0.48f),
        ['~'] = new Color(0.22f, 0.42f, 0.68f),
        ['='] = new Color(0.58f, 0.4f, 0.24f),
        ['f'] = new Color(0.5f, 0.6f, 0.32f),
        ['C'] = new Color(0.68f, 0.66f, 0.3f),
        ['F'] = new Color(0.58f, 0.62f, 0.36f),
        ['S'] = new Color(0.76f, 0.7f, 0.56f),
    };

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

    /// <summary>World (x,z) of the centre of tile (col,row).</summary>
    public static (float X, float Z) TileCenterXZ(LevelDefinition level, float col, float row) => level.GridToWorld(col, row);

    /// <summary>Ground height at a world position for this level (0 when no level).</summary>
    public static float GroundHeight(LevelDefinition? level, float x, float z)
    {
        if (level == null)
        {
            return 0f;
        }
        Heightfield? field = TerrainCache.Get(level);
        return field != null ? field.HeightAtWorld(x, z) : 0f;
    }

    /// <summary>World position of the centre of a tile, snapped to the ground surface.</summary>
    public static Vector3 TileCenter(LevelDefinition level, float col, float row)
    {
        var (x, z) = level.GridToWorld(col, row);
        return new Vector3(x, GroundHeight(level, x, z), z);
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

        Heightfield field = TerrainCache.Get(level);
        BuildTerrainMesh(root, level, field, addCollider);

        // Second pass: scatter props, scatter decorations (trees, bushes, flowers) and
        // blocking river colliders — all placed on the terrain surface.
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
                var pos = TileCenter(level, col, row);

                // A tile that is not walkable blocks movement (river water): a box from the
                // tile's floor down/up enough to stop walkers even in a valley.
                if (!mapping.Walkable)
                {
                    float h = pos.Y;
                    addCollider(new Vector3(pos.X, h + 0.25f, pos.Z),
                        new Vector3(level.TileSize, 1.5f, level.TileSize));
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
                        float px = pos.X + ox;
                        float pz = pos.Z + oz;
                        prop.Position = new Vector3(px, GroundHeight(level, px, pz), pz);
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
                            float fx = pos.X + dc * level.TileSize * 0.5f;
                            float fz = pos.Z + dr * level.TileSize * 0.5f;
                            fence.Position = new Vector3(fx, GroundHeight(level, fx, fz), fz);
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

        // Map border: invisible walls so the party cannot walk out of the level (tall
        // enough to cover the highest ground).
        float halfW = level.Width * level.TileSize * 0.5f;
        float halfH = level.Height * level.TileSize * 0.5f;
        float wallTop = field.MaxHeight + 6f;
        float wallY = (field.MinHeight + wallTop) * 0.5f;
        float wallH = wallTop - field.MinHeight;
        addCollider(new Vector3(0f, wallY, -halfH), new Vector3(level.Width * level.TileSize, wallH, 1f));
        addCollider(new Vector3(0f, wallY, halfH), new Vector3(level.Width * level.TileSize, wallH, 1f));
        addCollider(new Vector3(-halfW, wallY, 0f), new Vector3(1f, wallH, level.Height * level.TileSize));
        addCollider(new Vector3(halfW, wallY, 0f), new Vector3(1f, wallH, level.Height * level.TileSize));

        // Start position.
        return StartPosition(level);
    }

    /// <summary>
    /// Builds the terrain: one shared vertex-coloured mesh following the height field
    /// (smooth normals), plus one concave collision shape over the same triangles.
    /// </summary>
    private static void BuildTerrainMesh(Node3D root, LevelDefinition level, Heightfield field,
        Action<Vector3, Vector3> addCollider)
    {
        int w = level.Width;
        int h = level.Height;

        // SurfaceTool gives us smooth normals from the triangle mesh.
        var surf = new SurfaceTool();
        surf.Begin(Mesh.PrimitiveType.Triangles);
        Vertices outVerts = new Vertices();

        Vector3 V(int c, int r)
        {
            float x = (c - w * 0.5f) * level.TileSize;
            float z = (r - h * 0.5f) * level.TileSize;
            return new Vector3(x, field.Vertex(c, r), z);
        }

        Color ColorAt(int c, int r)
        {
            int tc = Math.Clamp(c, 0, w - 1);
            int tr = Math.Clamp(r, 0, h - 1);
            char ch = level.Tile(tc, tr);
            if (!TerrainColors.TryGetValue(ch, out var color))
            {
                color = TerrainColors['.'];
            }
            // Slight deterministic variation so the grass does not look flat-shaded.
            float n = 0.94f + 0.06f * MathF.Sin(c * 0.7f + r * 0.31f);
            // Vertex colours are used as albedo in linear space: convert the sRGB palette
            // (gamma ~2.2) so the terrain is not washed out.
            return new Color(
                MathF.Pow(color.R * n, 2.2f),
                MathF.Pow(color.G * n, 2.2f),
                MathF.Pow(color.B * n, 2.2f));
        }

        void Quad(int c, int r)
        {
            Vector3 v00 = V(c, r);
            Vector3 v10 = V(c + 1, r);
            Vector3 v01 = V(c, r + 1);
            Vector3 v11 = V(c + 1, r + 1);
            Color col = ColorAt(c, r);

            // Winding: Godot front face is clockwise seen from above when looking down -Y.
            void Tri(Vector3 a, Vector3 b, Vector3 d)
            {
                surf.SetColor(col);
                surf.SetUV(new Vector2(a.X * 0.25f, a.Z * 0.25f));
                surf.AddVertex(a);
                surf.SetColor(col);
                surf.SetUV(new Vector2(b.X * 0.25f, b.Z * 0.25f));
                surf.AddVertex(b);
                surf.SetColor(col);
                surf.SetUV(new Vector2(d.X * 0.25f, d.Z * 0.25f));
                surf.AddVertex(d);
                outVerts.Faces.Add(a);
                outVerts.Faces.Add(b);
                outVerts.Faces.Add(d);
            }
            Tri(v00, v10, v11);
            Tri(v00, v11, v01);
        }

        for (int r = 0; r < h; r++)
        {
            for (int c = 0; c < w; c++)
            {
                Quad(c, r);
            }
        }

        surf.GenerateNormals();
        surf.GenerateTangents();
        ArrayMesh mesh = surf.Commit();

        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 1f, 1f, 1f),
            VertexColorUseAsAlbedo = true,
            Roughness = 0.95f,
            Metallic = 0f,
            SpecularMode = BaseMaterial3D.SpecularModeEnum.Disabled,
        };
        mesh.SurfaceSetMaterial(0, material);

        var terrain = new MeshInstance3D
        {
            Name = "Terrain",
            Mesh = mesh,
        };
        root.AddChild(terrain);

        // Collision: one concave shape over the very same triangles (exact surface).
        var body = new StaticBody3D { Name = "TerrainBody", CollisionLayer = LayerConst.World, CollisionMask = 0 };
        var shape = new ConcavePolygonShape3D { BackfaceCollision = true };
        shape.SetFaces(outVerts.Faces.ToArray());
        body.AddChild(new CollisionShape3D { Shape = shape });
        root.AddChild(body);
    }

    private sealed class Vertices
    {
        public readonly List<Vector3> Faces = new();
    }

    private static class LayerConst
    {
        // Same value as GameSession.LayerWorld (bit 1).
        public const uint World = 1;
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
            return 0f;
        }
        return 0f;
    }

    private static bool SameChannel(LevelDefinition level, int col, int row, char ch)
    {
        char other = level.Tile(col, row);
        return other == ch || (ch == '~' && other == '=');
    }
}
