using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Standalone animation tuner (not the game): one hero, a dummy enemy, a free camera.
/// Keys 1/2/3/4 switch the hero class like the game (melee / ranged / mage / nature), a
/// left click plays the attack toward the enemy, Q/E rotate the camera. Placement and
/// timing settings are edited live and saved to data/tuner.json, which the game reads.
/// </summary>
public sealed partial class AnimationTuner : Node3D
{
    private HeroVisual _hero = null!;
    private EnemyVisual _enemy = null!;
    private Camera3D _camera = null!;
    private Node3D _effects = null!;
    private Label _hud = null!;
    private AttackStyle _style = AttackStyle.Melee;
    private TunerSettings _settings = new();
    private float _attackTimer;
    private bool _wasAttacking;
    private float _cameraYaw = Mathf.Pi;
    private float _cameraDistance = 6.5f;
    private float _cameraPitch = 0.55f;
    private string _lastSaved = "(jamais)";

    private static string SettingsPath => ProjectSettings.GlobalizePath("res://data/tuner.json");

    public override void _Ready()
    {
        _settings = new TunerSettings();
        TunerSettingsStore.Reload(SettingsPath);
        _settings = TunerSettingsStore.Current;

        BuildEnvironment();

        _hero = HeroVisual.Create(1, Colors.White, 1f, _style, female: false);
        AddChild(_hero);

        _enemy = EnemyVisual.Create(2, _settings.Enemy.Monster, "Dummy", 1f);
        AddChild(_enemy);

        _effects = new Node3D { Name = "Effects" };
        AddChild(_effects);

        _camera = new Camera3D { Name = "Camera", Fov = 60f, Near = 0.1f, Far = 300f, Current = true };
        AddChild(_camera);

        BuildHud();
        ApplyEnemyPosition();
        UpdateCamera(0f);
        RefreshHud();
    }

    private void BuildEnvironment()
    {
        var sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-50f, -35f, 0f),
            LightEnergy = 1.4f,
            ShadowEnabled = true,
        };
        AddChild(sun);
        var fill = new DirectionalLight3D { RotationDegrees = new Vector3(-20f, 150f, 0f), LightEnergy = 0.6f };
        AddChild(fill);
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.18f, 0.2f, 0.24f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.6f, 0.65f, 0.7f),
                AmbientLightEnergy = 0.8f,
            },
        });
        var ground = new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(60f, 60f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.34f, 0.31f), Roughness = 0.95f },
        };
        AddChild(ground);
        // 1 m grid lines help read distances (melee range 2 m, ranged 12 m).
        var lineMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1f, 1f, 1f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        lineMaterial.AlbedoColor = new Color(1f, 1f, 1f, 0.25f);
        for (int i = -10; i <= 10; i++)
        {
            foreach (bool alongX in new[] { true, false })
            {
                var line = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = alongX ? new Vector3(20f, 0.01f, 0.03f) : new Vector3(0.03f, 0.01f, 20f) },
                    MaterialOverride = lineMaterial,
                    Position = alongX ? new Vector3(0f, 0.005f, i) : new Vector3(i, 0.005f, 0f),
                };
                AddChild(line);
            }
        }
    }

    private void BuildHud()
    {
        var layer = new CanvasLayer { Name = "TunerHud" };
        AddChild(layer);
        _hud = new Label
        {
            Name = "Hud",
            Position = new Vector2(12f, 10f),
        };
        _hud.AddThemeFontSizeOverride("font_size", 15);
        layer.AddChild(_hud);
    }

    private void ApplyEnemyPosition()
    {
        float angle = Mathf.DegToRad(_settings.Enemy.Angle);
        float distance = _settings.Enemy.Distance;
        float x = MathF.Sin(angle) * distance;
        float z = MathF.Cos(angle) * distance;
        _enemy.Sync(new Position(x, 0f, z), MathF.Atan2(-x, -z), 100f, 100f, false, false, false, false, 0.016f);
    }

    private void UpdateCamera(float delta)
    {
        _ = delta;
        Vector3 focus = new Vector3(0f, 1.2f, 0f);
        Vector3 offset = new Vector3(0f, MathF.Sin(_cameraPitch), MathF.Cos(_cameraPitch)) * _cameraDistance;
        offset = offset.Rotated(Vector3.Up, _cameraYaw);
        _camera.GlobalPosition = focus + offset;
        _camera.LookAt(focus, Vector3.Up);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            Key k = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
            switch (k)
            {
                case Key.Key1: SetClass(AttackStyle.Melee); return;
                case Key.Key2: SetClass(AttackStyle.Ranged); return;
                case Key.Key3: SetClass(AttackStyle.Magic); return;
                case Key.Key4: SetClass(AttackStyle.Nature); return;
                case Key.F5: Save(); return;
                case Key.R: Reset(); return;
                case Key.W: _settings.Enemy.Distance = MathF.Max(0.5f, _settings.Enemy.Distance - 0.25f); RefreshHud(); return;
                case Key.S: _settings.Enemy.Distance += 0.25f; RefreshHud(); return;
                case Key.A: _settings.Enemy.Angle -= 15f; RefreshHud(); return;
                case Key.D: _settings.Enemy.Angle += 15f; RefreshHud(); return;
                case Key.T: AdjustPlacement(p => p.RotX += 5f); return;
                case Key.G: AdjustPlacement(p => p.RotX -= 5f); return;
                case Key.Y: AdjustPlacement(p => p.RotY += 5f); return;
                case Key.H: AdjustPlacement(p => p.RotY -= 5f); return;
                case Key.U: AdjustPlacement(p => p.RotZ += 5f); return;
                case Key.J: AdjustPlacement(p => p.RotZ -= 5f); return;
                case Key.O: AdjustPlacement(p => p.Grip = MathF.Min(1f, p.Grip + 0.02f)); return;
                case Key.P: AdjustPlacement(p => p.Grip = MathF.Max(0f, p.Grip - 0.02f)); return;
                // Weapon position offset (hand-local metres).
                case Key.Z: AdjustPlacement(p => p.OffsetX = MathF.Round((p.OffsetX + 0.01f) * 100f) / 100f); return;
                case Key.X: AdjustPlacement(p => p.OffsetX = MathF.Round((p.OffsetX - 0.01f) * 100f) / 100f); return;
                case Key.C: AdjustPlacement(p => p.OffsetY = MathF.Round((p.OffsetY + 0.01f) * 100f) / 100f); return;
                case Key.V: AdjustPlacement(p => p.OffsetY = MathF.Round((p.OffsetY - 0.01f) * 100f) / 100f); return;
                case Key.B: AdjustPlacement(p => p.OffsetZ = MathF.Round((p.OffsetZ + 0.01f) * 100f) / 100f); return;
                case Key.N: AdjustPlacement(p => p.OffsetZ = MathF.Round((p.OffsetZ - 0.01f) * 100f) / 100f); return;
                case Key.F1: _settings.Enemy.Monster = "mire_crawler"; RebuildEnemy(); return;
                case Key.F2: _settings.Enemy.Monster = "mire_brute"; RebuildEnemy(); return;
            }
        }
        if (@event is InputEventMouseButton mouse && mouse.Pressed)
        {
            if (mouse.ButtonIndex == MouseButton.Left)
            {
                StartAttack();
            }
            else if (mouse.ButtonIndex == MouseButton.WheelUp)
            {
                _cameraDistance = MathF.Max(2.5f, _cameraDistance - 0.6f);
            }
            else if (mouse.ButtonIndex == MouseButton.WheelDown)
            {
                _cameraDistance = MathF.Min(25f, _cameraDistance + 0.6f);
            }
        }
    }

    private void SetClass(AttackStyle style)
    {
        _style = style;
        _hero.SetAttackStyle(style);
        RefreshHud();
    }

    private void AdjustPlacement(Action<WeaponPlacement> change)
    {
        WeaponPlacement placement = _settings.For(_hero.CurrentWeaponKey);
        change(placement);
        TunerSettingsStore.Current = _settings;
        _hero.ReapplyWeaponPlacement();
        RefreshHud();
    }

    private void RebuildEnemy()
    {
        if (_enemy != null)
        {
            _enemy.QueueFree();
        }
        _enemy = EnemyVisual.Create(2, _settings.Enemy.Monster, "Dummy", 1f);
        AddChild(_enemy);
        ApplyEnemyPosition();
        RefreshHud();
    }

    private void StartAttack()
    {
        _attackTimer = _settings.AttackLockout;
        // The hero faces the enemy during the attack.
        float ex = _enemy.Position.X;
        float ez = _enemy.Position.Z;
        float yaw = MathF.Atan2(ex, ez);
        // Ranged/magic/nature: a projectile flies to the enemy (same colours as the game).
        if (_style != AttackStyle.Melee)
        {
            bool orb = _style == AttackStyle.Magic || _style == AttackStyle.Nature;
            Color color = _style == AttackStyle.Ranged ? new Color(1f, 0.8f, 0.35f)
                : _style == AttackStyle.Nature ? new Color(0.35f, 0.95f, 0.5f)
                : new Color(0.55f, 0.75f, 1f);
            var from = new Vector3(0f, 1.3f, 0f);
            var to = new Vector3(ex, 1.7f, ez);
            Projectile.Spawn(_effects, from, to, color, orb, onArrived: () =>
            {
                HitEffect.Spawn(_effects, to, color, big: false);
            });
        }
        _attackYaw = yaw;
        RefreshHud();
    }

    private float _attackYaw;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        // Q / E camera orbit (same reversed direction as the game's CameraRig).
        if (Input.IsKeyPressed(Key.Q))
        {
            _cameraYaw -= 1.8f * dt;
        }
        if (Input.IsKeyPressed(Key.E))
        {
            _cameraYaw += 1.8f * dt;
        }
        UpdateCamera(dt);

        bool attacking = _attackTimer > 0f;
        if (attacking)
        {
            _attackTimer = MathF.Max(0f, _attackTimer - dt);
        }
        // While striking, the hero faces the enemy; otherwise it keeps its orientation.
        float heroYaw = attacking ? _attackYaw : _hero.Rotation.Y;
        _hero.Sync(new Position(0f, 0f, 0f), heroYaw, 100f, 100f, false, moving: false, attacking: attacking, dashing: false, dt);
        _enemy.Sync(new Position(_enemy.Position.X, 0f, _enemy.Position.Z), _enemy.Rotation.Y, 100f, 100f, false, false, false, false, dt);
        _wasAttacking = attacking;
    }

    private void Save()
    {
        TunerSettingsStore.Save(_settings, SettingsPath);
        _lastSaved = DateTime.Now.ToString("HH:mm:ss");
        RefreshHud();
    }

    private void Reset()
    {
        _settings = new TunerSettings();
        TunerSettingsStore.Current = _settings;
        _hero.ReapplyWeaponPlacement();
        ApplyEnemyPosition();
        RefreshHud();
    }

    private void RefreshHud()
    {
        string styleName = _style switch
        {
            AttackStyle.Melee => "Melee",
            AttackStyle.Ranged => "Ranged",
            AttackStyle.Magic => "Magic",
            _ => "Nature",
        };
        WeaponPlacement placement = _settings.For(_hero.CurrentWeaponKey);
        _hud.Text =
            $"ANIMATION TUNER  —  classe : {styleName}   (1 Melee · 2 Ranged · 3 Mage · 4 Nature)\n" +
            $"Clic gauche : attaque   ·   Q/E : caméra   ·   molette : zoom\n" +
            $"W/S : distance ennemi ({_settings.Enemy.Distance:0.00} m)   ·   A/D : angle ({_settings.Enemy.Angle:0}°)   ·   F1/F2 : crawler/brute\n" +
            $"Arme {_hero.CurrentWeaponKey} : rot=({placement.RotX:0},{placement.RotY:0},{placement.RotZ:0})°  grip={placement.Grip:0.00}  long={placement.Length:0.00} m  offset=({placement.OffsetX:0.00},{placement.OffsetY:0.00},{placement.OffsetZ:0.00}) m\n" +
            $"T/G : rotX ±5  ·  Y/H : rotY ±5  ·  U/J : rotZ ±5  ·  O/P : grip ±0.02  ·  Z/X : offX ±0.01  ·  C/V : offY ±0.01  ·  B/N : offZ ±0.01\n" +
            $"F5 : sauvegarder   ·   R : défauts\n" +
            $"Sauvegardé : {_lastSaved}";
    }
}
