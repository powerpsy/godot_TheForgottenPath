using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Dev showcase for hero visuals: spawns a HeroVisual for each attack style and saves a PNG.
/// Run: godot --path . res://scenes/HeroPreview.tscn -- --out=res://docs/hero_preview.png
/// </summary>
public sealed partial class HeroPreview : Node3D
{
    private string _outPath = "res://docs/hero_preview.png";
    private int _frame;

    public override void _Ready()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--out=", StringComparison.Ordinal))
            {
                _outPath = arg.Substring("--out=".Length);
            }
        }
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-50f, -35f, 0f), LightEnergy = 1.5f, ShadowEnabled = true });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-20f, 150f, 0f), LightEnergy = 0.8f });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.2f, 0.22f, 0.26f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.65f, 0.7f, 0.75f),
                AmbientLightEnergy = 0.8f,
            },
        });
        var floor = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(30f, 30f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.35f, 0.32f), Roughness = 0.9f },
        };
        AddChild(floor);

        bool flipGender = Array.IndexOf(OS.GetCmdlineUserArgs(), "--female") >= 0;
        var styles = new[] { AttackStyle.Melee, AttackStyle.Ranged, AttackStyle.Magic };
        for (int i = 0; i < styles.Length; i++)
        {
            bool female = flipGender ? i != 1 : i == 1;
            var hero = HeroVisual.Create(100 + i, Colors.White, 1f, styles[i], female: female);
            hero.Position = new Vector3(-2.2f + i * 2.2f, 0f, 0f);
            AddChild(hero);
            // Drive the animation a little so it's in a natural pose.
            hero.Sync(new Position(hero.Position.X, 0f, hero.Position.Z), 0f, 100f, 100f, false, moving: false, attacking: false, dashing: false, 0.016f);
        }

        var camera = new Camera3D { Fov = 32f, Current = true };
        AddChild(camera);
        camera.Position = new Vector3(0f, 1.35f, 5.8f);
        camera.LookAt(new Vector3(0f, 1.0f, 0f));
    }

    public override void _Process(double delta)
    {
        _frame++;
        // --attack: keep the heroes striking so the weapon trails render in the capture.
        if (System.Array.IndexOf(OS.GetCmdlineUserArgs(), "--attack") >= 0)
        {
            // Pulse attacks so each swing replays and the sweep trail shows mid-arc.
            bool attacking = ((int)(_frame / 18) % 2) == 0;
            foreach (Node child in GetChildren())
            {
                if (child is HeroVisual hero)
                {
                    hero.Sync(new Position(hero.Position.X, 0f, hero.Position.Z), 0f, 100f, 100f, false, moving: false, attacking: attacking, dashing: false, (float)delta);
                }
            }
        }
        if (_frame == 17)
        {
            var image = GetViewport().GetTexture().GetImage();
            string global = ProjectSettings.GlobalizePath(_outPath);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(global)!);
            image.SavePng(global);
            GD.Print($"[heropreview] saved {global}");
            GetTree().Quit();
        }
    }
}
