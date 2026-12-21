using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Enemy presentation using Quaternius "Ultimate Monsters" (CC0): a single GLB with its own
/// rig and embedded clips named "CharacterArmature|Idle", "…|Walk", "…|Punch", "…|Death"…
/// (blue animals use "Attack"/"Walk"/"Idle"/"Death"). Health bar + hit flash like the heroes.
/// </summary>
public sealed partial class EnemyVisual : Node3D, IEntityVisual
{
    private Node3D _model = null!;
    private AnimationPlayer? _animation;
    private MeshInstance3D _healthBar = null!;
    private StandardMaterial3D _healthMaterial = null!;
    private readonly List<StandardMaterial3D> _materials = new();
    private float _flashRemaining;
    private string _currentAnimation = "";
    private bool _dead;
    private float _attackLockout;
    private float _visualYaw;
    private bool _hasVisualYaw;
    private string _prefix = "CharacterArmature|";

    private string _idleClip = "";
    private string _walkClip = "";
    private string _attackClip = "";
    private string _hitClip = "";
    private string _deathClip = "";

    public int EntityId { get; private set; }
    public float ModelScale { get; private set; } = 1f;

    public static EnemyVisual Create(int entityId, string monsterId, string name, float scale)
    {
        var visual = new EnemyVisual { EntityId = entityId, ModelScale = scale };
        visual.Build(monsterId, name, scale);
        return visual;
    }

    private void Build(string monsterId, string name, float scale)
    {
        string modelName = monsterId switch
        {
            "mire_crawler" => "Green_Blob",
            "mire_brute" => "Orc",
            _ => "Mushnub",
        };
        string path = $"res://assets/models/enemies/{modelName}.glb";
        if (ResourceLoader.Exists(path))
        {
            _model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
            // Quaternius monsters are authored ~1.8-2 m tall; fit to the requested scale.
            _model.Scale = Vector3.One * scale;
            AddChild(_model);
            _animation = _model.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
            ResolveClips();
            CollectMaterials();
        }
        else
        {
            var material = new StandardMaterial3D { AlbedoColor = Colors.Red };
            _materials.Add(material);
            _model = new MeshInstance3D { Mesh = new CapsuleMesh(), MaterialOverride = material };
            AddChild(_model);
        }

        _healthMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.2f, 0.18f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = true,
        };
        _healthBar = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(0.9f, 0.1f) },
            MaterialOverride = _healthMaterial,
            Position = new Vector3(0f, 2.1f * scale, 0f),
            Visible = false,
        };
        AddChild(_healthBar);

        if (_animation != null)
        {
            _animation.AnimationFinished += OnAnimationFinished;
            Play(_idleClip, force: true);
        }
        _ = name;
    }

    private void ResolveClips()
    {
        if (_animation == null)
        {
            return;
        }
        foreach (StringName raw in _animation.GetAnimationList())
        {
            string clip = raw.ToString();
            string shortName = clip.Contains('|') ? clip.Substring(clip.LastIndexOf('|') + 1) : clip;
            if (_idleClip == "" && shortName == "Idle") _idleClip = clip;
            if (_walkClip == "" && (shortName == "Walk" || shortName == "Run" || shortName == "Gallop")) _walkClip = clip;
            if (_attackClip == "" && (shortName == "Punch" || shortName == "Bite_Front" || shortName == "Attack" || shortName == "Attack_Headbutt" || shortName == "Headbutt")) _attackClip = clip;
            if (_hitClip == "" && (shortName == "HitReact" || shortName == "HitRecieve" || shortName == "Idle_HitReact_Left")) _hitClip = clip;
            if (_deathClip == "" && shortName == "Death") _deathClip = clip;
        }
        // Loop idle/walk.
        foreach (string clip in new[] { _idleClip, _walkClip })
        {
            if (clip != "" && _animation.HasAnimation(clip))
            {
                _animation.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
            }
        }
    }

    private void CollectMaterials()
    {
        foreach (var mesh in _model.FindChildren("*", "MeshInstance3D", recursive: true, owned: false))
        {
            if (mesh is not MeshInstance3D instance)
            {
                continue;
            }
            for (int i = 0; i < instance.GetSurfaceOverrideMaterialCount(); i++)
            {
                var copy = instance.GetActiveMaterial(i)?.Duplicate() as Material;
                if (copy != null)
                {
                    instance.SetSurfaceOverrideMaterial(i, copy);
                }
                if (copy is StandardMaterial3D standard)
                {
                    _materials.Add(standard);
                }
            }
        }
    }

    private void Play(string clip, bool force = false)
    {
        if (_animation == null || clip == "")
        {
            return;
        }
        if (!_animation.HasAnimation(clip))
        {
            return;
        }
        if (!force && _currentAnimation == clip)
        {
            return;
        }
        _currentAnimation = clip;
        _animation.Play(clip);
    }

    private void OnAnimationFinished(StringName animationName)
    {
        if (_attackClip != "" && animationName.ToString() == _attackClip)
        {
            _currentAnimation = "";
            Play(_dead ? _deathClip : _idleClip, force: true);
        }
    }

    public void SetAttackStyle(AttackStyle style)
    {
        // Enemies always use their own embedded attack animation.
        _ = style;
    }

    public void Sync(in Position position, float yaw, float currentHealth, float maxHealth, bool dead, bool moving, bool attacking, bool dashing, float delta, float speed = 0f)
    {
        Position = new Vector3(position.X, position.Y, position.Z);
        if (!_hasVisualYaw)
        {
            _visualYaw = yaw;
            _hasVisualYaw = true;
        }
        else
        {
            _visualYaw = Mathf.LerpAngle(_visualYaw, yaw, 1f - Mathf.Exp(-10f * delta));
        }
        Rotation = new Vector3(0f, _visualYaw, 0f);

        float ratio = maxHealth <= 0f ? 0f : Mathf.Clamp(currentHealth / maxHealth, 0f, 1f);
        _healthBar.Visible = !dead && ratio < 0.999f;
        _healthBar.Scale = new Vector3(ratio, 1f, 1f);
        _healthBar.Position = new Vector3((ratio - 1f) * 0.45f, _healthBar.Position.Y, 0f);

        _dead = dead;
        _attackLockout = Mathf.Max(0f, _attackLockout - delta);
        _ = dashing;

        if (dead)
        {
            Play(_deathClip);
        }
        else if (attacking)
        {
            _attackLockout = 0.45f;
            Play(_attackClip, force: true);
        }
        else if (_attackLockout <= 0f)
        {
            Play(moving ? _walkClip : _idleClip);
        }

        AdvanceFlash(delta);
    }

    public void FlashHit() => _flashRemaining = 0.12f;

    private void AdvanceFlash(float delta)
    {
        if (_flashRemaining > 0f)
        {
            _flashRemaining -= delta;
        }
        bool visible = _flashRemaining > 0f;
        foreach (var material in _materials)
        {
            material.EmissionEnabled = visible;
            if (visible)
            {
                material.Emission = new Color(1f, 0.15f, 0.1f);
                material.EmissionEnergyMultiplier = 2.5f;
            }
        }
    }
}
