using System;
using System.Collections.Generic;
using Godot;

namespace ArannaLike;

/// <summary>
/// Dev-only showcase: lays out CC0 outfit / weapon models in a row and saves a PNG
/// screenshot, so the operator can approve them before integration. Run with:
///   godot --path . res://scenes/Preview.tscn
/// </summary>
public sealed partial class Preview : Node3D
{
    private string _outPath = "res://docs/preview_outfits.png";
    private readonly List<string> _models = new();
    private int _frame;
    private int _expected;

    public override void _Ready()
    {
        // Models listed on the command line after "--" or default set.
        string[] args = OS.GetCmdlineUserArgs();
        foreach (string arg in args)
        {
            if (arg.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || arg.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
            {
                _models.Add(arg);
            }
            else if (arg.StartsWith("--out=", StringComparison.Ordinal))
            {
                _outPath = arg.Substring("--out=".Length);
            }
        }
        if (_models.Count == 0)
        {
            _models.Add("res://assets/models/preview/Female_Ranger.glb");
            _models.Add("res://assets/models/preview/Male_Ranger.glb");
            _models.Add("res://assets/models/preview/Female_Peasant.glb");
            _models.Add("res://assets/models/preview/Male_Peasant.glb");
        }
        _expected = _models.Count;

        AddEnvironment();
        LayoutModels();

        // Hide the preview from the game HUD by not loading it; this scene is standalone.
    }

    private void AddEnvironment()
    {
        var sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-45f, -35f, 0f),
            LightEnergy = 1.4f,
            ShadowEnabled = true,
        };
        AddChild(sun);
        var fill = new DirectionalLight3D { RotationDegrees = new Vector3(-15f, 150f, 0f), LightEnergy = 0.8f };
        AddChild(fill);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.2f, 0.22f, 0.26f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.6f, 0.65f, 0.7f),
                AmbientLightEnergy = 0.8f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
        var floor = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(40f, 40f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.33f, 0.3f), Roughness = 0.9f },
        };
        AddChild(floor);
    }

    private void LayoutModels()
    {
        float spacing = 1.6f;
        float startX = -(_models.Count - 1) * spacing * 0.5f;
        float maxHeight = 0f;
        for (int i = 0; i < _models.Count; i++)
        {
            string path = _models[i];
            if (!ResourceLoader.Exists(path))
            {
                GD.Print($"[preview] missing {path}");
                continue;
            }
            var scene = GD.Load<PackedScene>(path);
            var model = scene.Instantiate<Node3D>();
            // Normalise: fit to a human height of ~1.8 m so every model is comparable.
            var bounds = ComputeAabb(model);
            float height = bounds.Size.Y;
            if (height > 0.01f)
            {
                float scale = 1.8f / height;
                model.Scale = Vector3.One * scale;
            }
            model.Position = new Vector3(startX + i * spacing, 0f, 0f);
            AddChild(model);
            maxHeight = Mathf.Max(maxHeight, 1.8f);
            GD.Print($"[preview] {path} height={height:0.00}");
        }

        var camera = new Camera3D { Fov = 30f, Current = true };
        AddChild(camera);
        float width = Mathf.Max(3f, _models.Count * spacing);
        float dist = width * 0.9f + 2f;
        camera.Position = new Vector3(0f, 1.5f, dist * 0.75f);
        camera.LookAt(new Vector3(0f, 0.95f, 0f));
        _ = maxHeight;
    }

    private static Aabb ComputeAabb(Node3D node)
    {
        var result = new Aabb();
        bool any = false;
        foreach (var child in node.FindChildren("*", "MeshInstance3D", recursive: true, owned: false))
        {
            if (child is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            var box = mesh.GetAabb();
            // Transform in global space relative to node (approx: use global transform).
            var gt = mesh.GlobalTransform;
            var transformed = gt * box;
            if (!any)
            {
                result = transformed;
                any = true;
            }
            else
            {
                result = result.Merge(transformed);
            }
        }
        return any ? result : new Aabb(Vector3.Zero, Vector3.One * 1.8f);
    }

    public override void _Process(double delta)
    {
        _frame++;
        if (_frame == 20)
        {
            var image = GetViewport().GetTexture().GetImage();
            string global = ProjectSettings.GlobalizePath(_outPath);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(global)!);
            image.SavePng(global);
            GD.Print($"[preview] saved {global}");
            GetTree().Quit();
        }
    }
}
