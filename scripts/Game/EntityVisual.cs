using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Presentation layer for one ECS entity: a CC0 character model (idle/walk/attack/die)
/// + nameplate + health bar + hit flash. Pure view: never owns gameplay state.
/// Supports two animation naming schemes: KayKit Adventurers (Idle, Walking_A,
/// 1H_Melee_Attack_Slice, 1H_Ranged_Shoot, Spellcast_Shoot, Death_A) and Kenney
/// mini-characters (idle, walk, attack-melee-right, die).
/// </summary>
public sealed partial class EntityVisual : Node3D, IEntityVisual
{
    private Node3D _model = null!;
    private MeshInstance3D _healthBar = null!;
    private StandardMaterial3D _healthMaterial = null!;
    private AnimationPlayer? _animation;
    private readonly List<StandardMaterial3D> _materials = new();
    private float _flashRemaining;
    private string _currentAnimation = "";
    private bool _dead;
    private float _attackLockout;
    private AttackStyle _attackStyle = AttackStyle.Melee;

    public int EntityId { get; private set; }
    public float ModelScale { get; private set; } = 1f;

    // Candidate clip names, tried in order (KayKit first, then Kenney).
    private static readonly string[] IdleClips = { "Idle", "idle" };
    private static readonly string[] WalkClips = { "Walking_A", "Running_A", "walk" };
    private static readonly string[] DieClips = { "Death_A", "die" };
    private static readonly string[] MeleeClips = { "1H_Melee_Attack_Slice_Diagonal", "1H_Melee_Attack_Slice_Horizontal", "1H_Melee_Attack_Chop", "attack-melee-right" };
    private static readonly string[] RangedClips = { "1H_Ranged_Shoot", "2H_Ranged_Shoot", "1H_Ranged_Shooting", "attack-melee-right" };
    private static readonly string[] MagicClips = { "Spellcast_Shoot", "Spellcast_Raise", "Spellcast_Long", "Spellcasting", "attack-melee-right" };

    /// <summary>
    /// Creates the visual for an entity. <paramref name="modelPath"/> is a .glb asset;
    /// entities without a model fall back to a capsule of <paramref name="color"/>.
    /// </summary>
    public static EntityVisual Create(int entityId, string name, Color color, float scale, string? modelPath = null)
    {
        var visual = new EntityVisual { EntityId = entityId, ModelScale = scale };

        if (!string.IsNullOrEmpty(modelPath) && ResourceLoader.Exists(modelPath))
        {
            var scene = GD.Load<PackedScene>(modelPath);
            var instance = scene.Instantiate<Node3D>();
            instance.Scale = Vector3.One * scale;
            visual._model = instance;
            visual.AddChild(instance);
            visual.CollectMaterialsAndAnimation();
        }
        else
        {
            var material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.75f };
            visual._materials.Add(material);
            visual._model = new MeshInstance3D
            {
                Mesh = new CapsuleMesh { Radius = 0.45f * scale, Height = 1.7f * scale },
                MaterialOverride = material,
                Position = new Vector3(0f, 0.85f * scale, 0f),
            };
            visual.AddChild(visual._model);
        }

        visual._healthMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.85f, 0.2f, 0.18f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            NoDepthTest = true,
        };
        visual._healthBar = new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2(1f, 0.12f) },
            MaterialOverride = visual._healthMaterial,
            Position = new Vector3(0f, 2.0f * scale, 0f),
            Visible = false,
        };
        visual.AddChild(visual._healthBar);

        if (visual._animation != null)
        {
            visual.PlayFirst(IdleClips, force: true);
        }
        return visual;
    }

    private void CollectMaterialsAndAnimation()
    {
        _animation = _model.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
        if (_animation != null)
        {
            _animation.AnimationFinished += OnAnimationFinished;
            // KayKit clips import without a loop flag; walking/idle must loop.
            foreach (var clip in new[] { "Idle", "idle", "Walking_A", "walk", "Running_A" })
            {
                if (_animation.HasAnimation(clip))
                {
                    _animation.GetAnimation(clip).LoopMode = Animation.LoopModeEnum.Linear;
                }
            }
        }
        foreach (var mesh in _model.FindChildren("*", "MeshInstance3D", recursive: true, owned: false))
        {
            if (mesh is not MeshInstance3D instance)
            {
                continue;
            }
            for (int i = 0; i < instance.GetSurfaceOverrideMaterialCount(); i++)
            {
                // One material per surface so hit flash does not affect every entity.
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

    private string? FirstAvailable(string[] candidates)
    {
        if (_animation == null)
        {
            return null;
        }
        foreach (var clip in candidates)
        {
            if (_animation.HasAnimation(clip))
            {
                return clip;
            }
        }
        return null;
    }

    private void PlayFirst(string[] candidates, bool force = false)
    {
        var clip = FirstAvailable(candidates);
        if (clip == null)
        {
            return;
        }
        if (!force && _currentAnimation == clip)
        {
            return;
        }
        _currentAnimation = clip;
        _animation!.Play(clip);
    }

    /// <summary>Walking animation plays faster than the authored 1x to look more dynamic.</summary>
    private const float WalkSpeedScale = 1.6f;

    /// <summary>Dash animation plays much faster, matching the burst of speed.</summary>
    private const float DashSpeedScale = 2.6f;

    private bool IsAttackClip(string clip)
    {
        return clip.Contains("Attack") || clip.Contains("attack") || clip.Contains("Shoot") || clip.Contains("Spellcast");
    }

    private void OnAnimationFinished(StringName animationName)
    {
        if (IsAttackClip(animationName.ToString()))
        {
            _currentAnimation = "";
            PlayFirst(_dead ? DieClips : IdleClips, force: true);
        }
    }

    /// <summary>Sets the attack animation family (melee / ranged / magic) from the character's style.</summary>
    public void SetAttackStyle(AttackStyle style) => _attackStyle = style;

    /// <summary>Called every frame by the session with the entity state.</summary>
    public void Sync(in Position position, float yaw, float currentHealth, float maxHealth, bool dead, bool moving, bool attacking, bool dashing, float delta, float speed = 0f)
    {
        Position = new Vector3(position.X, position.Y, position.Z);
        Rotation = new Vector3(0f, yaw, 0f);

        float ratio = maxHealth <= 0f ? 0f : Mathf.Clamp(currentHealth / maxHealth, 0f, 1f);
        _healthBar.Visible = !dead && ratio < 0.999f;
        _healthBar.Scale = new Vector3(ratio, 1f, 1f);
        _healthBar.Position = new Vector3((ratio - 1f) * 0.5f, _healthBar.Position.Y, 0f);

        _dead = dead;
        _attackLockout = Mathf.Max(0f, _attackLockout - delta);

        if (dead)
        {
            PlayFirst(DieClips);
        }
        else if (attacking)
        {
            _attackLockout = 0.45f;
            PlayFirst(AttackClipsFor(_attackStyle), force: true);
        }
        else if (_attackLockout <= 0f)
        {
            PlayFirst(moving ? WalkClips : IdleClips);
        }

        if (_animation != null)
        {
            _animation.SpeedScale = dead || attacking || _attackLockout > 0f
                ? 1f
                : dashing ? DashSpeedScale : moving ? WalkSpeedScale : 1f;
        }

        AdvanceFlash(delta);
    }

    private static string[] AttackClipsFor(AttackStyle style) => style switch
    {
        AttackStyle.Ranged => RangedClips,
        AttackStyle.Magic => MagicClips,
        _ => MeleeClips,
    };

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
