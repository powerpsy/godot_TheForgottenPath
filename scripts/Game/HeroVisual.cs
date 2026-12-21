using System;
using System.Collections.Generic;
using System.Linq;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Modular Quaternius hero: a base outfit (Peasant = combattant, Ranger = ranger, and the
/// Peasant again for the mage), a separate weapon attached to the right hand bone, and
/// shared animations from UAL1/UAL2. The outfit and weapon change dynamically with the
/// attack style (equipment chosen in the inventory). Same visual contract as EntityVisual
/// (Sync, FlashHit, SetAttackStyle).
/// </summary>
public sealed partial class HeroVisual : Node3D, IEntityVisual
{
    private Node3D _model = null!;
    private Node3D? _weapon;
    private WeaponTrail? _weaponTrail;
    private BoneAttachment3D? _handAttachment;
    private AnimationPlayer? _animation;
    private AnimationTree? _upperTree;

    private MeshInstance3D _healthBar = null!;
    private StandardMaterial3D _healthMaterial = null!;
    private readonly List<StandardMaterial3D> _materials = new();
    private float _flashRemaining;
    private string _currentAnimation = "";
    private bool _dead;
    private float _attackLockout;
    private float _visualYaw;
    private bool _hasVisualYaw;
    private bool _modelIsFemale;
    private bool _upperAttackActive;
    private bool _wasAttacking;
    private AttackStyle _attackStyle = AttackStyle.Melee;
    private string _outfitKey = "";
    private string _weaponKey = "";
    private string _attackClip = "Sword_Regular_A";

    public int EntityId { get; private set; }
    public float ModelScale { get; private set; } = 1f;
    /// <summary>Combined model scale (outfit scale x ModelScale), used to scale card-by-card ground speeds.</summary>
    public float CombinedScale => _outfitScale * ModelScale;

    // Animation clips from the Universal Animation Library (UAL1/UAL2).
    private const string IdleClip = "Idle";
    private const string WalkClip = "Walk";
    private const string RunClip = "Jog_Fwd";
    private const string DieClip = "Death01";
    // Melee attack variations: one is picked at random for each swing (see PickMeleeClip).
    private static readonly string[] MeleeClips = { "Sword_Regular_A", "Sword_Regular_B", "Melee_Hook" };
    // Every clip that counts as a melee strike (used to detect the end of an attack animation).
    private static readonly string[] MeleeAttackClips = { "Sword_Regular_A", "Sword_Regular_B", "Melee_Hook", "Sword_Regular_C", "Sword_Attack" };
    private readonly Random _random = new();
    // No free bow clip in UAL standard: OverhandThrow stands in until a bow clip is provided.
    private const string RangedClip = "OverhandThrow";
    private const string MagicClip = "Spell_Simple_Shoot";
    private const string HitClip = "Hit_Chest";
    private const string DashClip = "Roll"; // played fast enough to fit the 0.24 s dash burst

    private const float TurnSpeed = 12f; // how fast the visual yaw catches up (1/s)
    private const float WalkSpeedScale = 1.5f;
    private const float RunSpeedScale = 1.7f;
    private const float DashSpeedScale = 2.6f;
    // Roll clip squeezed into the dash duration (1.47 s / 0.312 s); the dash speed follows it.

    /// <summary>
    /// Ground speed (m/s) implied by the Jog_Fwd clip at outfit scale 1.16 (the Peasant
    /// outfit), measured from the planted-foot travel (~6.76 m/s). Dividing the real
    /// horizontal speed by the scaled value keeps the feet planted (no sliding); the
    /// character's MovementSpeed attribute drives that real speed.
    /// </summary>
    private const float JogClipGroundSpeedAtScale = 6.76f;
    private const float JogClipReferenceScale = 1.16f;
    private float _outfitScale = 1f;

    /// <summary>Outfit per equipment type: combattant (Peasant), ranger (Ranger), mage (Peasant).</summary>
    public static string OutfitFor(AttackStyle style, bool female) => style switch
    {
        AttackStyle.Ranged => female ? "Female_Ranger" : "Male_Ranger",
        _ => female ? "Female_Peasant" : "Male_Peasant",
    };

    public static string WeaponFor(AttackStyle style) => style switch
    {
        AttackStyle.Ranged => "Bow_Wooden",
        AttackStyle.Magic => "Staff",
        AttackStyle.Nature => "WoodenStaff",
        _ => "Claymore",
    };

    public static HeroVisual Create(int entityId, Color color, float scale, AttackStyle initialStyle, bool female)
    {
        _ = color;
        var visual = new HeroVisual { EntityId = entityId, ModelScale = scale, _female = female };
        visual._attackStyle = initialStyle;
        visual.Build();
        return visual;
    }

    private void Build()
    {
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
            Position = new Vector3(0f, 2.0f, 0f),
            Visible = false,
        };
        AddChild(_healthBar);

        SetOutfit(OutfitFor(_attackStyle, _female));
        SetWeapon(WeaponFor(_attackStyle));
        Play(IdleClip, force: true);
    }

    private bool _female;
    public void SetFemale(bool female) => _female = female;
    public bool IsFemale => _female;

    /// <summary>Rebuilds the outfit model and re-attaches the animation library + weapon.</summary>
    public void SetOutfit(string key)
    {
        if (key == _outfitKey || string.IsNullOrEmpty(key))
        {
            return;
        }
        if (_model != null)
        {
            _model.QueueFree();
        }
        _materials.Clear();
        _upperTree?.QueueFree();
        _upperTree = null;
        _animation = null;
        _handAttachment = null;
        _weapon = null;
        if (_weaponTrail != null)
        {
            _weaponTrail.Weapon = null;
            _weaponTrail.QueueFree();
            _weaponTrail = null;
        }
        _outfitKey = key;

        string path = $"res://assets/models/outfits/{key}.glb";
        if (!ResourceLoader.Exists(path))
        {
            return;
        }
        _model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        // Peasant outfits are ~1.55 m tall, Ranger ~1.85 m: normalise to ~1.8 m.
        float outfitScale = key.EndsWith("Peasant") ? 1.16f : 0.98f;
        _outfitScale = outfitScale;
        _model.Scale = Vector3.One * outfitScale * ModelScale;
        _modelIsFemale = key.StartsWith("Female", StringComparison.Ordinal);
        AddChild(_model);
        AttachBaseBody(key);
        CollectMaterials();
        _animation = HumanoidAnimations.Attach(_model);
        if (_animation != null)
        {
            _animation.AnimationFinished += OnAnimationFinished;
            _upperTree = BuildUpperTree(_animation, _model);
        }
        _handAttachment = HumanoidAnimations.FindHand(_model) as BoneAttachment3D;
        if (!string.IsNullOrEmpty(_weaponKey))
        {
            AttachWeapon(_weaponKey);
        }
        _currentAnimation = "";
        Play(IdleClip, force: true);
    }

    /// <summary>
    /// Outfits are clothing pieces without a head/neck; the visible body parts (head, face,
    /// eyes, hair) come from the Quaternius base character inside the same skeleton. The
    /// base character shares the exact 65-bone rig, so its meshes are re-parented under the
    /// outfit's Skeleton3D.
    /// </summary>
    private void AttachBaseBody(string outfitKey)
    {
        bool female = outfitKey.StartsWith("Female", StringComparison.Ordinal);
        string basePath = female
            ? "res://assets/models/heroes/Superhero_Female.glb"
            : "res://assets/models/heroes/Superhero_Male.glb";
        if (!ResourceLoader.Exists(basePath))
        {
            return;
        }
        var targetSkeleton = _model.FindChild("Skeleton3D", true, false) as Skeleton3D;
        if (targetSkeleton == null)
        {
            return;
        }
        var baseModel = GD.Load<PackedScene>(basePath).Instantiate<Node3D>();
        foreach (var child in baseModel.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mesh)
            {
                continue;
            }
            mesh.GetParent()?.RemoveChild(mesh);
            targetSkeleton.AddChild(mesh);
        }
        baseModel.QueueFree();
    }

    public void SetWeapon(string key)
    {
        if (key == _weaponKey)
        {
            return;
        }
        _weaponKey = key;
        AttachWeapon(key);
    }

    /// <summary>Re-applies the current tuner placement to the attached weapon (live preview).</summary>
    public void ReapplyWeaponPlacement()
    {
        if (_weapon != null && !string.IsNullOrEmpty(_weaponKey))
        {
            FitWeapon(_weapon, _weaponKey);
            if (_weaponTrail != null)
            {
                _weaponTrail.TipLocal = TrailPoint(_weapon);
            }
        }
    }

    /// <summary>Key of the currently attached weapon model (for the tuner).</summary>
    public string CurrentWeaponKey => _weaponKey;

    private void AttachWeapon(string key)
    {
        if (_weaponTrail != null)
        {
            _weaponTrail.Weapon = null;
            _weaponTrail.QueueFree();
            _weaponTrail = null;
        }
        if (_weapon != null)
        {
            _weapon.QueueFree();
            _weapon = null;
        }
        if (string.IsNullOrEmpty(key) || _handAttachment == null)
        {
            return;
        }
        string path = $"res://assets/models/weapons/{key}.glb";
        if (!ResourceLoader.Exists(path))
        {
            return;
        }
        var weapon = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        // Tint the untextured staff materials (Wood, Ice, Wizard_Staff...) by material name.
        TintWeapon(weapon, key);
        _weapon = weapon;
        _handAttachment.AddChild(weapon);
        // Rescale the weapon to a realistic length and put the grip in the hand.
        FitWeapon(weapon, key);
        // Built-in Godot 4.8 particle trail along the weapon, shown while striking.
        // Trail colour by weapon family: pale blue for staves, gold for bows,
        // grey-steel for blades (never plain white).
        Color trailColor = key switch
        {
            "WoodenStaff" => new Color(0.45f, 0.9f, 0.55f), // nature magic: green
            "Staff" or "IceStaff" or "Wizard_Staff" or "Cleric_Staff" => new Color(0.52f, 0.68f, 0.92f),
            "Bow_Wooden" or "Bow_Wooden2" or "Bow_Golden" or "Bow_Evil" => new Color(0.95f, 0.72f, 0.28f),
            "Claymore" => new Color(0.62f, 0.66f, 0.72f),
            _ => new Color(0.68f, 0.7f, 0.74f),
        };
        _weaponTrail = WeaponTrail.Create(trailColor);
        AddChild(_weaponTrail);
        _weaponTrail.Weapon = weapon;
        _weaponTrail.TipLocal = TrailPoint(weapon);
        // Always-on flame trail: visible from attachment (not only while striking).
        _weaponTrail.SetActive(true);
    }

    /// <summary>
    /// Places the sweep trail at the weapon end farthest from the hand (blade tip / staff
    /// head), expressed in the weapon node's local space.
    /// </summary>
    private static Vector3 TrailPoint(Node3D weapon)
    {
        var bounds = new Aabb();
        bool any = false;
        foreach (var child in weapon.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            var box = mesh.GetAabb();
            bounds = any ? bounds.Merge(box) : box;
            any = true;
        }
        if (!any)
        {
            return new Vector3(0f, 1f, 0f);
        }
        // The hand is at (0,0,0) in the weapon's parent space; convert it into weapon-local space.
        Vector3 localHand = weapon.Transform.AffineInverse() * Vector3.Zero;
        Vector3 top = new Vector3(bounds.Position.X + bounds.Size.X * 0.5f, bounds.End.Y, bounds.Position.Z + bounds.Size.Z * 0.5f);
        Vector3 bottom = new Vector3(top.X, bounds.Position.Y, top.Z);
        return top.DistanceTo(localHand) > bottom.DistanceTo(localHand) ? top : bottom;
    }

    private void FitWeapon(Node3D weapon, string key)
    {
        // Placement comes from the animation tuner settings (data/tuner.json), which are
        // shared with the game: length, hand-relative rotation and grip point per weapon
        // family. Defaults reproduce the code values (perpendicular to the forearm).
        WeaponPlacement placement = TunerSettingsStore.Current.For(key);
        float targetLength = placement.Length;
        if (key == "Scepter")
        {
            targetLength = 0.6f;
        }
        else if (!key.StartsWith("Bow", StringComparison.Ordinal) && !key.Contains("Staff", StringComparison.Ordinal)
                 && key != "Claymore")
        {
            targetLength = 1.1f;
        }
        // Compute the model's bounds in local space.
        var bounds = new Aabb();
        bool any = false;
        foreach (var child in weapon.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            var box = mesh.GetAabb();
            bounds = any ? bounds.Merge(box) : box;
            any = true;
        }
        if (!any || bounds.Size.Y <= 0.001f)
        {
            return;
        }
        float scale = targetLength / bounds.Size.Y;
        weapon.Scale = Vector3.One * scale;
        // The right-hand bone's local +Y runs along the forearm: the 90 deg X default
        // puts the weapon along the hand's forward axis, perpendicular to the forearm.
        weapon.RotationDegrees = new Vector3(placement.RotX, placement.RotY, placement.RotZ);
        float gripY = bounds.Position.Y + bounds.Size.Y * placement.Grip;
        // Shifting along Z slides the weapon through the fist so the hand holds the grip.
        weapon.Position = new Vector3(
            placement.OffsetX,
            placement.OffsetY,
            -gripY * scale + placement.OffsetZ);
    }
    private static void TintWeapon(Node3D weapon, string key)
    {
        Color tint = key switch
        {
            "Staff" => new Color(0.85f, 0.65f, 0.35f),      // wood + gold orb
            "WoodenStaff" => new Color(0.55f, 0.4f, 0.25f),
            "IceStaff" => new Color(0.5f, 0.75f, 1f),
            "Wizard_Staff" => new Color(0.6f, 0.45f, 0.9f),
            "Cleric_Staff" => new Color(0.95f, 0.82f, 0.4f),
            "Bow_Wooden" => new Color(0.65f, 0.45f, 0.25f),
            _ => new Color(0.8f, 0.82f, 0.85f),
        };
        foreach (var child in weapon.FindChildren("*", "MeshInstance3D", true, false))
        {
            if (child is not MeshInstance3D mesh || mesh.Mesh == null)
            {
                continue;
            }
            var mat = new StandardMaterial3D
            {
                AlbedoColor = tint,
                Metallic = 0.1f,
                Roughness = 0.7f,
            };
            mesh.MaterialOverride = mat;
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

    private bool HasClip(string clip) => _animation != null && _animation.HasAnimation(clip);

    private void Play(string clip, bool force = false)
    {
        if (_animation == null || !HasClip(clip))
        {
            return;
        }
        if (!force && _currentAnimation == clip)
        {
            return;
        }
        _currentAnimation = clip;
        _animation.Play(clip);
        _animation.SpeedScale = 1f;
    }

    /// <summary>Picks a random melee attack variation that exists in the shared library.</summary>
    private string PickMeleeClip()
    {
        var available = new List<string>();
        foreach (string clip in MeleeClips)
        {
            if (_animation != null && _animation.HasAnimation(clip))
            {
                available.Add(clip);
            }
        }
        if (available.Count == 0)
        {
            return MeleeClips[0];
        }
        return available[_random.Next(available.Count)];
    }

    private void OnAnimationFinished(StringName animationName)
    {
        string clip = animationName.ToString();
        if (clip == RangedClip || clip == MagicClip || Array.IndexOf(MeleeAttackClips, clip) >= 0)
        {
            _currentAnimation = "";
            Play(_dead ? DieClip : IdleClip, force: true);
        }
    }

    public void SetAttackStyle(AttackStyle style)
    {
        if (style == _attackStyle)
        {
            return;
        }
        _attackStyle = style;
        SetOutfit(OutfitFor(style, _female));
        SetWeapon(WeaponFor(style));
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
            // Smooth the model turn (shortest arc, frame-rate independent) instead of
            // snapping to the simulation yaw: the character rotates continuously.
            _visualYaw = Mathf.LerpAngle(_visualYaw, yaw, 1f - Mathf.Exp(-TurnSpeed * delta));
        }
        Rotation = new Vector3(0f, _visualYaw, 0f);

        float ratio = maxHealth <= 0f ? 0f : Mathf.Clamp(currentHealth / maxHealth, 0f, 1f);
        _healthBar.Visible = !dead && ratio < 0.999f;
        _healthBar.Scale = new Vector3(ratio, 1f, 1f);
        _healthBar.Position = new Vector3((ratio - 1f) * 0.45f, _healthBar.Position.Y, 0f);

        _dead = dead;
        _attackLockout = Mathf.Max(0f, _attackLockout - delta);

        if (dead)
        {
            Play(DieClip);
        }
        else if (attacking)
        {
            _attackLockout = TunerSettingsStore.Current.AttackLockout;
            string attackClip = _attackClip;
            if (!_wasAttacking)
            {
                // A new swing starts: melee picks a random variation.
                _attackClip = _attackStyle == AttackStyle.Melee
                    ? PickMeleeClip()
                    : _attackStyle switch
                    {
                        AttackStyle.Ranged => RangedClip,
                        AttackStyle.Magic => MagicClip,
                        AttackStyle.Nature => MagicClip,
                        _ => MeleeClips[0],
                    };
                attackClip = _attackClip;
            }
            if (moving && _upperTree != null)
            {
                // Attack while running: the upper-body layer plays the strike over the
                // locomotion clip (legs keep running), see BuildUpperTree.
                Play(RunClip);
                if (!_upperAttackActive)
                {
                    _upperAttackActive = PlayUpperAttack(attackClip);
                }
            }
            else
            {
                _upperAttackActive = false;
                DeactivateUpperTree();
                if (!_wasAttacking)
                {
                    Play(attackClip, force: true);
                }
            }
        }
        else if (_attackLockout <= 0f)
        {
            _upperAttackActive = false;
            DeactivateUpperTree();
            Play(dashing ? DashClip : moving ? RunClip : IdleClip);
        }

        if (_animation != null)
        {
            if (dead || attacking || _attackLockout > 0f)
            {
                // The strike fits the attack window: the clip plays faster/slower so its
                // whole length lands inside AttackLockout (melee variations differ in length).
                if (!dead && _attackStyle == AttackStyle.Melee && _animation.HasAnimation(_attackClip))
                {
                    float length = (float)_animation.GetAnimation(_attackClip).Length;
                    float window = MathF.Max(0.1f, TunerSettingsStore.Current.AttackLockout);
                    _animation.SpeedScale = Mathf.Clamp(length / window, 0.5f, 3f);
                }
                else
                {
                    _animation.SpeedScale = 1f;
                }
            }
            else if (dashing)
            {
                _animation.SpeedScale = DashRules.RollPlaybackSpeed;
            }
            else if (moving)
            {
                // Foot-plant sync: play the run clip at the character's real ground speed.
                float clipSpeed = JogClipGroundSpeedAtScale * (_outfitScale * ModelScale) / JogClipReferenceScale;
                _animation.SpeedScale = speed > 0.05f
                    ? Mathf.Clamp(speed / clipSpeed, 0.3f, 2.5f)
                    : RunSpeedScale;
            }
            else
            {
                _animation.SpeedScale = 1f;
            }
        }

        _wasAttacking = attacking;
        // Always-on weapon flame trail, only hidden on death so corpses do not glow.
        _weaponTrail?.SetActive(!dead);
        AdvanceFlash(delta);
    }


    private static AnimationTree? BuildUpperTree(AnimationPlayer player, Node3D root)
    {
        if (!player.HasAnimation("Sword_Regular_A"))
        {
            return null;
        }
        var tree = new AnimationTree { Name = "UpperTree", Active = false };
        var blend = new AnimationNodeBlendTree();
        // The attack layer is a Blend2 mixing the locomotion clip (input 0, full body) with
        // the attack clip FILTERED to the upper-body bones (input 1). blend_amount 0 = run,
        // 1 = attack. This is the setup that actually layers the arm animation.
        var loco = new AnimationNodeAnimation { Animation = "Jog_Fwd" };
        var clip = new AnimationNodeAnimation { Animation = "Sword_Regular_A", FilterEnabled = true };
        // Only upper-body/arm tracks are layered: legs, root and pelvis keep the loco clip.
        var sample = player.GetAnimation("Sword_Regular_A");
        for (int i = 0; i < sample.GetTrackCount(); i++)
        {
            string path = sample.TrackGetPath(i).ToString();
            string bone = path.Contains(':') ? path[(path.LastIndexOf(':') + 1)..] : "";
            bool upper = bone.StartsWith("spine", StringComparison.Ordinal)
                || bone.StartsWith("neck", StringComparison.Ordinal)
                || bone == "Head"
                || bone.StartsWith("upperarm_", StringComparison.Ordinal)
                || bone.StartsWith("lowerarm_", StringComparison.Ordinal)
                || bone.StartsWith("hand_", StringComparison.Ordinal)
                || bone.StartsWith("clavicle_", StringComparison.Ordinal);
            if (upper)
            {
                clip.SetFilterPath(path, true);
            }
        }
        var mix = new AnimationNodeBlend2();
        blend.AddNode("loco", loco);
        blend.AddNode("clip", clip);
        blend.AddNode("mix", mix, new Vector2(0, 2));
        blend.ConnectNode("mix", 0, "loco");
        blend.ConnectNode("mix", 1, "clip");
        blend.ConnectNode("output", 0, "mix");
        tree.TreeRoot = blend;
        root.AddChild(tree);
        tree.RootNode = tree.GetPathTo(root);
        tree.AnimPlayer = tree.GetPathTo(player);
        tree.Set("parameters/mix/blend_amount", 0f);
        return tree;
    }

    /// <summary>Plays a clip over the current locomotion with the upper-body mask (attack while running).</summary>
    public bool PlayUpperAttack(string clip)
    {
        if (_upperTree == null || _animation == null || !_animation.HasAnimation(clip))
        {
            return false;
        }
        var blendTree = _upperTree.TreeRoot as AnimationNodeBlendTree;
        if (blendTree == null)
        {
            return false;
        }
        if (blendTree.GetNode("clip") is AnimationNodeAnimation animNode)
        {
            animNode.Animation = clip;
        }
        if (blendTree.GetNode("loco") is AnimationNodeAnimation locoNode)
        {
            locoNode.Animation = RunClip;
        }
        _upperTree.Active = true;
        _upperTree.Set("parameters/mix/blend_amount", 1f);
        return true;
    }

    private void DeactivateUpperTree()
    {
        if (_upperTree != null && _upperTree.Active)
        {
            _upperTree.Active = false;
            // The tree owned the AnimationPlayer: force the next Play() to restart the clip.
            _currentAnimation = "";
        }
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
