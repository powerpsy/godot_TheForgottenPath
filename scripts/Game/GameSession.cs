using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Owns the ECS world, the content database and the presentation nodes.
/// Main.cs only wires input, camera and HUD to this class.
/// </summary>
public sealed partial class GameSession : Node3D
{
    public const string ContentPath = "res://data/content.json";
    public const string LevelPath = "res://data/level.json";

    public const int LayerWorld = 1;
    public const int LayerPlayer = 2;
    public const int LayerEnemy = 3;

    /// <summary>KayKit characters are authored ~3.3 m tall; 0.55 brings them to ~1.8 m.</summary>
    private const float AdventurerScale = 0.55f;

    private readonly Dictionary<int, IEntityVisual> _visuals = new();
    private readonly Dictionary<int, string?> _models = new();
    private readonly RandomNumberGenerator _spawnRng = new();
    private ArenaDefinition _arena = new();
    private LevelDefinition? _level;
    private Node3D _arenaRoot = null!;
    private Node3D _effectsRoot = null!;
    private ProceduralAudio? _audio;
    private MeshInstance3D? _targetRing;
    private float _frameDelta = 1f / 60f;
    private CharacterBody3D? _playerBody;
    private CameraRig? _camera;
    private float _yawAtSpawn;

    /// <summary>Yaw applied to the player when no manual input is given (set by the camera rig).</summary>
    public float PlayerFacingYaw => _yawAtSpawn;

    public EcsWorld World { get; private set; } = null!;
    /// <summary>Campaign map definition (grid of tiles) when a level file was loaded.</summary>
    public LevelDefinition? Level => _level;
    public Simulation Simulation { get; private set; } = null!;
    public CampaignContent Content { get; private set; } = null!;
    public int PlayerEntityId { get; private set; }

    /// <summary>True when the entity uses the EnemyVisual (Ultimate Monsters) presentation.</summary>
    public bool HasEnemyVisual(int entity) => _visuals.TryGetValue(entity, out var v) && v is EnemyVisual;

    public bool PlayerMovingManually { get; private set; }
    public Vector3 PlayerMoveDirection { get; private set; }

    public bool GameOver =>
        PlayerEntityId != 0
        && World.TryGet<Health>(PlayerEntityId, out var health)
        && health.Dead;

    public static GameSession Create(CampaignContent content, string seed, CameraRig? camera)
    {
        var session = new GameSession { Name = "GameSession" };
        // Settings saved by the standalone animation tuner (weapon placements, ...).
        TunerSettingsStore.Reload(ProjectSettings.GlobalizePath("res://" + TunerSettingsStore.DefaultPath));
        session.Content = content;
        session._camera = camera;
        session._yawAtSpawn = camera?.CameraYaw ?? MathF.PI;
        // Campaign map from data/level.json when present; the arena is the fallback.
        string levelPath = ProjectSettings.GlobalizePath(LevelPath);
        if (System.IO.File.Exists(levelPath))
        {
            session._level = LevelLoader.Load(levelPath);
        }
        ulong simulationSeed = SeedFrom(seed);
        session.World = new EcsWorld();
        session.Simulation = new Simulation(session.World, new Rng(simulationSeed));
        // The player moves with WASD; aggro keeps target selection but never steers the player.
        session.Simulation.Aggro.PlayerControlled = true;
        session._spawnRng.Seed = simulationSeed;
        return session;
    }

    private static ulong SeedFrom(string seed)
    {
        ulong hash = 14695981039346656037UL;
        foreach (char c in seed)
        {
            hash ^= c;
            hash *= 1099511628211UL;
        }
        return hash | 1UL;
    }

    public override void _Ready()
    {
        _arena = Content.Arena;
        BuildArena();
        SpawnPlayer();
        SpawnCompanions();
        SpawnWave(1);

        Simulation.Cleanup.EntityRemoved += OnEntityRemoved;
        Simulation.Combat.HitLanded += OnHitLanded;
        Simulation.Combat.EnemyDied += OnEnemyDied;
        Simulation.Nature.RegenerationCast += OnRegenerationCast;

        _effectsRoot = new Node3D { Name = "CombatEffects" };
        AddChild(_effectsRoot);
        _audio = new ProceduralAudio(this, volumeDb: -8f);
    }

    // ------------------------------------------------------------------
    // Arena
    // ------------------------------------------------------------------
    private void BuildArena()
    {
        _arenaRoot = new Node3D { Name = "Arena" };
        AddChild(_arenaRoot);

        // With a campaign level the terrain mesh + concave shape provide the ground
        // (hills and valleys: no flat infinite plane). The arena keeps its flat plane.
        if (_level != null)
        {
            LevelBuilder.Build(_arenaRoot, _level, AddCollider);
        }
        else
        {
            var floorBody = new StaticBody3D { Name = "FloorBody", CollisionLayer = LayerWorld, CollisionMask = 0 };
            floorBody.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D() });
            _arenaRoot.AddChild(floorBody);
            ArenaBuilder.Build(_arenaRoot, _arena, AddCollider);
        }

        AddChild(new DirectionalLight3D
        {
            Name = "Sun",
            RotationDegrees = new Vector3(-52f, -38f, 0f),
            LightEnergy = 1.15f,
            ShadowEnabled = true,
        });

        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.55f, 0.65f, 0.78f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.55f, 0.6f, 0.7f),
            AmbientLightEnergy = 0.6f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
        };
        AddChild(new WorldEnvironment { Environment = environment });
    }

    private static readonly Vector3[] PillarPositions =
        ArenaBuilder.Pillars;

    /// <summary>Adds an invisible blocking box (collision only).</summary>
    private void AddCollider(Vector3 position, Vector3 size)
    {
        var body = new StaticBody3D
        {
            Position = position,
            CollisionLayer = LayerWorld,
            CollisionMask = 0,
        };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _arenaRoot.AddChild(body);
    }

    // ------------------------------------------------------------------
    // Spawns
    // ------------------------------------------------------------------
    private void SpawnPlayer()
    {
        var curve = Content.Curve(1);
        int entity = World.CreateEntity();
        PlayerEntityId = entity;
        Vector3 start = _level != null ? LevelBuilder.StartPosition(_level) : Vector3.Zero;

        World.Add(entity, new Position(start.X, start.Y, start.Z));
        World.Add(entity, new Rotation(_yawAtSpawn));
        World.Add(entity, new Velocity(0f, 0f));
        World.Add(entity, new PlayerTag());
        World.Add(entity, new PartyMember { Slot = 0 });
        var attributes = new Attributes { Strength = 6, Dexterity = 4, Intelligence = 4, MovementSpeed = 4 };
        World.Add(entity, new MoveSpeed { Value = CharacterRules.MoveSpeed(attributes) });
        World.Add(entity, new Aggro { Target = 0, DetectionRange = 40f, HostileToPlayer = false });
        var skillSet = new Skills { Armor = 2, Melee = 1 };
        var style = new AttackStyleComponent { Style = AttackStyle.Melee };
        World.Add(entity, attributes);
        World.Add(entity, skillSet);
        World.Add(entity, style);
        World.Add(entity, CharacterActions.BuildAttack(style, attributes, skillSet));
        var progression = ProgressionRules.NewProgression();
        progression.ExperienceToNext = curve.ExperienceToNext;
        World.Add(entity, progression);
        World.Add(entity, new DisplayName { Value = "Aryn" });
        World.Add(entity, new Health { Current = curve.PlayerHealth, Max = curve.PlayerHealth });
        World.Add(entity, new DashState());

        _visuals[entity] = SpawnHeroVisual(entity, AttackStyle.Melee, female: false);

        _playerBody = new CharacterBody3D
        {
            Name = "PlayerBody",
            CollisionLayer = LayerPlayer,
            CollisionMask = LayerWorld | LayerEnemy,
            Position = start,
        };
        _playerBody.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.45f, Height = 1.7f },
            Position = new Vector3(0f, 0.85f, 0f),
        });
        _playerBody.SetMeta("ecs_entity", entity);
        AddChild(_playerBody);
    }

    private void SpawnCompanion(int slot, Vector3 position)
    {
        int entity = World.CreateEntity();
        World.Add(entity, new Position(position.X, position.Y, position.Z));
        World.Add(entity, new Rotation(0f));
        World.Add(entity, new Velocity(0f, 0f));
        World.Add(entity, new PartyMember { Slot = slot });
        World.Add(entity, new Aggro { Target = 0, DetectionRange = 12f, HostileToPlayer = false });
        // Companions specialise: 1 = ranged, 2 = melee, 3 = magic.
        var attributes = slot switch
        {
            1 => new Attributes { Strength = 4, Dexterity = 8, Intelligence = 3, MovementSpeed = 6 },
            2 => new Attributes { Strength = 8, Dexterity = 4, Intelligence = 2, MovementSpeed = 3 },
            _ => new Attributes { Strength = 3, Dexterity = 4, Intelligence = 8, MovementSpeed = 4 },
        };
        World.Add(entity, new MoveSpeed { Value = CharacterRules.MoveSpeed(attributes) });
        var skillSet = slot switch
        {
            1 => new Skills { Ranged = 2, Armor = 1 },
            2 => new Skills { Melee = 2, Armor = 2 },
            _ => new Skills { AttackMagic = 2, NatureMagic = 1 },
        };
        var style = new AttackStyleComponent
        {
            Style = slot switch
            {
                1 => AttackStyle.Ranged,
                2 => AttackStyle.Melee,
                _ => AttackStyle.Magic,
            },
        };
        World.Add(entity, attributes);
        World.Add(entity, skillSet);
        World.Add(entity, style);
        World.Add(entity, CharacterActions.BuildAttack(style, attributes, skillSet));
        var progression = ProgressionRules.NewProgression();
        progression.ExperienceToNext = Content.Curve(1).ExperienceToNext;
        World.Add(entity, progression);
        World.Add(entity, new DisplayName { Value = slot switch { 1 => "Mira", 2 => "Bram", _ => "Elowen" } });
        World.Add(entity, new Health { Current = 60f, Max = 60f });

        var initialStyle = slot switch { 1 => AttackStyle.Ranged, 2 => AttackStyle.Melee, _ => AttackStyle.Magic };
        _visuals[entity] = SpawnHeroVisual(entity, initialStyle, female: slot == 1);
    }

    private void SpawnCompanions()
    {
        float back = _yawAtSpawn + MathF.PI;
        Vector3 start = _level != null ? LevelBuilder.StartPosition(_level) : Vector3.Zero;
        for (int slot = 1; slot <= 3; slot++)
        {
            float side = (slot - 2) * 1.8f;
            // The follow target is behind the leader: back by 2.4m plus slot spacing.
            float distance = 2.4f + 1.6f * slot;
            float cx = start.X + MathF.Sin(back) * distance + MathF.Cos(back) * side;
            float cz = start.Z + MathF.Cos(back) * distance - MathF.Sin(back) * side;
            var position = new Vector3(cx, LevelBuilder.GroundHeight(_level, cx, cz), cz);
            SpawnCompanion(slot, position);
        }
    }

    /// <summary>Current wave number (1-based) and remaining enemies matter for the HUD.</summary>
    public int Wave { get; private set; }
    public bool WaveCleared => WaveSpawned && CountAliveEnemies() == 0 && !GameOver;
    private bool WaveSpawned { get; set; }

    public void SpawnWave(int wave)
    {
        Wave = wave;
        WaveSpawned = true;
        if (_level != null && _level.Waves.Count > 0)
        {
            var monsters = _level.Waves[(wave - 1) % _level.Waves.Count];
            Vector3 playerPos = GetPlayerPosition();
            // Spawn the wave on the level's spawn points, farthest first, so the party has
            // time to see them coming.
            var points = new List<Vector3>();
            foreach (var spawn in _level.Spawns)
            {
                points.Add(LevelBuilder.TileCenter(_level, spawn.Col, spawn.Row));
            }
            points.Sort((a, b) => b.DistanceTo(playerPos).CompareTo(a.DistanceTo(playerPos)));
            for (int i = 0; i < monsters.Count; i++)
            {
                Vector3 point;
                if (points.Count > 0)
                {
                    // Spread the wave over the whole level (not only the farthest points):
                    // walk the sorted list from farthest to nearest, reusing points when
                    // there are more monsters than spawn points.
                    int count = points.Count;
                    int index = (int)MathF.Floor(i * count / (float)MathF.Max(1, monsters.Count));
                    index = Math.Clamp(index, 0, count - 1);
                    int ringIndex = i / Math.Max(1, count);
                    if (ringIndex == 0)
                    {
                        point = points[index];
                    }
                    else
                    {
                        // Several monsters can share one spawn point on big waves: spread
                        // them around it on a small golden-angle ring (deterministic).
                        float angle = ringIndex * 2.399963f + (i % count) * 0.61f;
                        float radius = 1.2f + (ringIndex % 4) * 0.7f;
                        Vector3 basePoint = points[index];
                        point = basePoint + new Vector3(MathF.Cos(angle) * radius, 0f, MathF.Sin(angle) * radius);
                        point.Y = LevelBuilder.GroundHeight(_level, point.X, point.Z);
                    }
                }
                else
                {
                    point = FindSpawnPoint();
                }
                SpawnMonster(monsters[i], point);
            }
            return;
        }
        int crawlers = 2 + wave;
        int brutes = wave >= 2 ? 1 + wave / 2 : 0;
        for (int i = 0; i < crawlers; i++)
        {
            SpawnMonster("mire_crawler", FindSpawnPoint());
        }
        for (int i = 0; i < brutes; i++)
        {
            SpawnMonster("mire_brute", FindSpawnPoint());
        }
    }

    public void SpawnMonster(string monsterId, Vector3 position)
    {
        var def = Content.Monster(monsterId);
        int entity = World.CreateEntity();

        World.Add(entity, new Position(position.X, position.Y, position.Z));
        World.Add(entity, new Rotation(0f));
        World.Add(entity, new Velocity(0f, 0f));
        World.Add(entity, new EnemyTag());
        World.Add(entity, new MoveSpeed { Value = def.MoveSpeed });
        World.Add(entity, new Aggro { Target = 0, DetectionRange = def.DetectionRange, HostileToPlayer = true });
        World.Add(entity, new MeleeAttack
        {
            Range = def.AttackRange,
            Cooldown = def.AttackCooldown,
            DamageMin = def.DamageMin,
            DamageMax = def.DamageMax,
        });
        World.Add(entity, new ExperienceReward { Amount = def.Experience });
        World.Add(entity, new DisplayName { Value = def.Name });
        World.Add(entity, new Health { Current = def.Health, Max = def.Health });

        Color color = def.Color is { Length: >= 3 }
            ? new Color(def.Color[0], def.Color[1], def.Color[2])
            : new Color(0.6f, 0.3f, 0.3f);
        _ = color;
        // Ultimate Monsters (Quaternius): Green_Blob for the fast crawler, Orc for the brute.
        var enemyVisual = EnemyVisual.Create(entity, def.Id, def.Name, def.Scale);
        enemyVisual.Name = $"{def.Name}_{entity}";
        AddChild(enemyVisual);
        _visuals[entity] = enemyVisual;
        _models[entity] = null;
    }

    private Vector3 FindSpawnPoint()
    {
        float half = _arena.Size * 0.5f - 2f;
        for (int attempt = 0; attempt < 32; attempt++)
        {
            var candidate = new Vector3(_spawnRng.RandfRange(-half, half), 0f, _spawnRng.RandfRange(-half, half));
            if (candidate.Length() < 8f)
            {
                continue; // Never spawn on top of the player.
            }
            bool nearPillar = false;
            foreach (var pillar in PillarPositions)
            {
                if (new Vector3(candidate.X - pillar.X, 0f, candidate.Z - pillar.Z).Length() < 2.2f)
                {
                    nearPillar = true;
                    break;
                }
            }
            if (!nearPillar)
            {
                return candidate;
            }
        }
        return new Vector3(half * 0.5f, 0f, half * 0.5f);
    }

    private EntityVisual SpawnVisual(int entity, string name, Color color, float scale, string? modelPath = null)
    {
        var visual = EntityVisual.Create(entity, name, color, scale, modelPath);
        visual.Name = $"{name}_{entity}";
        AddChild(visual);
        _models[entity] = modelPath;
        return visual;
    }

    /// <summary>Hero visual: modular Quaternius outfit + weapon + UAL animation library.</summary>
    private HeroVisual SpawnHeroVisual(int entity, AttackStyle style, bool female)
    {
        var visual = HeroVisual.Create(entity, new Color(0.3f, 0.55f, 0.95f), 1f, style, female);
        visual.Name = $"Hero_{entity}";
        AddChild(visual);
        _models[entity] = "res://assets/models/outfits/" + HeroVisual.OutfitFor(style, female) + ".glb";
        return visual;
    }

    // ------------------------------------------------------------------
    // Frame loop
    // ------------------------------------------------------------------
    public override void _Process(double delta)
    {
        if (Paused)
        {
            return;
        }
        Advance((float)delta);
    }

    /// <summary>When true the simulation is suspended (the inventory screen sets this).</summary>
    public bool Paused { get; set; }

    /// <summary>
    /// One deterministic frame step: apply player intent, run the simulation, resolve player
    /// collision and sync views. Public so headless tests can drive the session without a scene loop.
    /// </summary>
    public void Advance(float dt)
    {
        // The global game speed (`§` key) is applied with Engine.TimeScale in Main: Godot
        // then scales every delta (simulation tick, animations, visual effects, camera),
        // so movement, attacks, cooldowns and clips accelerate together.
        _frameDelta = dt;
        ApplyPlayerInput();
        Simulation.Tick(dt);
        SnapEntitiesToGround();
        ApplyPlayerCollision();
        SyncVisuals();
    }

    // ------------------------------------------------------------------
    // Inventory actions: style, attributes, skills (all re-build attack stats)
    // ------------------------------------------------------------------
    public void SetAttackStyle(int entity, AttackStyle style)
    {
        if (!World.TryGet<AttackStyleComponent>(entity, out var styleComp))
        {
            return;
        }
        if (World.Has<Stunned>(entity) && World.Get<Stunned>(entity).Remaining > 0f)
        {
            return;
        }
        CharacterActions.SetStyle(ref styleComp, style);
        World.Set(entity, styleComp);
        RebuildAttack(entity);
        // Equipment follows the style at once (works while paused in the inventory).
        if (_visuals.TryGetValue(entity, out var visual))
        {
            visual.SetAttackStyle(style);
            if (visual is HeroVisual hero)
            {
                bool female = hero.IsFemale;
                _models[entity] = "res://assets/models/outfits/" + HeroVisual.OutfitFor(style, female) + ".glb";
            }
        }
    }

    /// <summary>Converts every party member (player and companions) to one attack style.</summary>
    public void SetPartyStyle(AttackStyle style)
    {
        foreach (var (entity, _) in World.Query<PartyMember>())
        {
            SetAttackStyle(entity, style);
        }
    }

    public bool SpendAttribute(int entity, AttributeKind kind)
    {
        if (!World.TryGet<Progression>(entity, out var progression)
            || !World.TryGet<Attributes>(entity, out var attributes))
        {
            return false;
        }
        if (!CharacterActions.SpendAttribute(ref progression, ref attributes, kind))
        {
            return false;
        }
        World.Set(entity, progression);
        World.Set(entity, attributes);
        World.Get<MoveSpeed>(entity).Value = CharacterRules.MoveSpeed(attributes);
        RebuildAttack(entity);
        return true;
    }

    public bool SpendSkill(int entity, SkillKind kind)
    {
        if (!World.TryGet<Progression>(entity, out var progression)
            || !World.TryGet<Skills>(entity, out var skills))
        {
            return false;
        }
        if (!CharacterActions.SpendSkill(ref progression, ref skills, kind))
        {
            return false;
        }
        World.Set(entity, progression);
        World.Set(entity, skills);
        RebuildAttack(entity);
        return true;
    }

    private void RebuildAttack(int entity)
    {
        if (!World.TryGet<AttackStyleComponent>(entity, out var style)
            || !World.TryGet<Attributes>(entity, out var attributes)
            || !World.TryGet<Skills>(entity, out var skills))
        {
            return;
        }
        var attack = CharacterActions.BuildAttack(style, attributes, skills);
        if (World.TryGet<MeleeAttack>(entity, out var old))
        {
            attack.CooldownRemaining = MathF.Min(old.CooldownRemaining, attack.Cooldown);
        }
        World.Set(entity, attack);
    }

    /// <summary>Called every frame by the camera rig with camera-relative movement.</summary>
    public void SetPlayerIntent(Vector3 direction, bool manuallyMoving)
    {
        PlayerMoveDirection = direction;
        PlayerMovingManually = manuallyMoving;
    }

    /// <summary>Late-binds the camera (built after the session so it can be its stable target).</summary>
    public void AttachCamera(CameraRig camera)
    {
        if (camera == null)
        {
            return;
        }
        _camera = camera;
        _yawAtSpawn = camera.CameraYaw;
        if (World.TryGet<Rotation>(PlayerEntityId, out _))
        {
            World.Get<Rotation>(PlayerEntityId).Yaw = _yawAtSpawn;
        }
    }

    private void ApplyPlayerInput()
    {
        if (PlayerEntityId == 0 || GameOver)
        {
            return;
        }
        if (!World.Has<Velocity>(PlayerEntityId))
        {
            return;
        }

        ref var velocity = ref World.Get<Velocity>(PlayerEntityId);

        // Active dash: the burst overrides normal movement for its short duration.
        if (World.TryGet<DashState>(PlayerEntityId, out var dash) && dash.BoostRemaining > 0f)
        {
            // Dash distance now matches the Roll animation: the ground speed of the Roll clip
            // (scaled to the current outfit) x its playback rate, so the body rolls over the
            // ground instead of sliding. One full clip is played over DashRules.BoostDuration.
            float scale = _visuals.TryGetValue(PlayerEntityId, out var playerVisual) && playerVisual is HeroVisual heroVisual
                ? heroVisual.CombinedScale
                : 1f;
            float dashSpeed = DashRules.DashSpeed(scale);
            velocity.X = dash.DirX * dashSpeed;
            velocity.Z = dash.DirZ * dashSpeed;
            World.Get<Rotation>(PlayerEntityId).Yaw = MathF.Atan2(dash.DirX, dash.DirZ);
            return;
        }

        if (!PlayerMovingManually)
        {
            // No manual input: stop. Without this reset the last velocity would keep
            // pushing the player forever (MovementSystem applies it every step).
            velocity.X = 0f;
            velocity.Z = 0f;
            return;
        }

        float speed = World.Get<MoveSpeed>(PlayerEntityId).Value;
        velocity.X = PlayerMoveDirection.X * speed;
        velocity.Z = PlayerMoveDirection.Z * speed;
        World.Get<Rotation>(PlayerEntityId).Yaw = MathF.Atan2(velocity.X, velocity.Z);
    }

    /// <summary>
    /// Starts a dash in <paramref name="direction"/> (normalized XZ). Returns false when
    /// the dash is on cooldown, the player is dead, stunned or the move has no direction.
    /// When direction is zero, the current facing is used.
    /// </summary>
    public bool TryDash(Vector3 direction)
    {
        if (PlayerEntityId == 0 || GameOver || Paused)
        {
            return false;
        }
        if (!World.TryGet<DashState>(PlayerEntityId, out var dash))
        {
            return false;
        }
        if (dash.CooldownRemaining > 0f)
        {
            return false;
        }
        if (World.TryGet<Stunned>(PlayerEntityId, out var stun) && stun.Remaining > 0f)
        {
            return false;
        }

        float dx = direction.X;
        float dz = direction.Z;
        float length = MathF.Sqrt(dx * dx + dz * dz);
        if (length < 0.0001f)
        {
            float yaw = World.TryGet<Rotation>(PlayerEntityId, out var rot) ? rot.Yaw : 0f;
            dx = MathF.Sin(yaw);
            dz = MathF.Cos(yaw);
            length = 1f;
        }
        dash.DirX = dx / length;
        dash.DirZ = dz / length;
        dash.BoostRemaining = DashRules.BoostDuration;
        dash.CooldownRemaining = DashRules.Cooldown;
        World.Set(PlayerEntityId, dash);

        // Face the dash direction immediately.
        World.Get<Rotation>(PlayerEntityId).Yaw = MathF.Atan2(dash.DirX, dash.DirZ);
        return true;
    }

    /// <summary>Remaining dash cooldown in seconds (0 = ready), for the HUD.</summary>
    public float PlayerDashCooldown
    {
        get
        {
            if (PlayerEntityId != 0 && World.TryGet<DashState>(PlayerEntityId, out var dash))
            {
                return dash.CooldownRemaining;
            }
            return 0f;
        }
    }

    /// <summary>One party member as shown in the top-right hero panel.</summary>
    public readonly record struct PartyPanelInfo(
        int Entity,
        string Name,
        string? ModelPath,
        bool IsLeader,
        bool Dead,
        float HealthRatio,
        float HealthCurrent,
        float HealthMax,
        float AttackCharge,
        float DashCooldown,
        bool HasDash,
        AttackStyle Style);

    /// <summary>
    /// Snapshot of the party for the HUD. <c>AttackCharge</c> goes from 0 (just attacked / far
    /// from the target) to 1 (attack ready: the ring reaches 360 degrees and the next swing lands).
    /// <c>DashCooldown</c> is 0 when the dash is available.
    /// </summary>
    public List<PartyPanelInfo> GetPartyPanel()
    {
        var party = new List<PartyPanelInfo>();
        foreach (var (entity, member) in World.Query<PartyMember>())
        {
            if (!World.TryGet<Health>(entity, out var health) || !World.TryGet<DisplayName>(entity, out var display))
            {
                continue;
            }
            float charge = 0f;
            if (World.TryGet<MeleeAttack>(entity, out var attack) && attack.Cooldown > 0f)
            {
                charge = 1f - Mathf.Clamp(attack.CooldownRemaining / attack.Cooldown, 0f, 1f);
            }
            float dash = World.TryGet<DashState>(entity, out var dashState) ? dashState.CooldownRemaining : 0f;
            bool hasDash = World.Has<DashState>(entity);
            AttackStyle style = World.TryGet<AttackStyleComponent>(entity, out var styleComp) ? styleComp.Style : AttackStyle.Melee;
            party.Add(new PartyPanelInfo(
                entity,
                display.Value,
                _models.TryGetValue(entity, out var model) ? model : null,
                member.Slot == 0,
                health.Dead,
                health.Max <= 0f ? 0f : Mathf.Clamp(health.Current / health.Max, 0f, 1f),
                health.Current,
                health.Max,
                Mathf.Clamp(charge, 0f, 1f),
                dash,
                hasDash,
                style));
        }
        party.Sort((a, b) =>
        {
            int sa = World.TryGet<PartyMember>(a.Entity, out var ma) ? ma.Slot : 0;
            int sb = World.TryGet<PartyMember>(b.Entity, out var mb) ? mb.Slot : 0;
            return sa.CompareTo(sb);
        });
        return party;
    }

    /// <summary>Presentation-side collision: the ECS position is authoritative, the body mirrors it.</summary>
    private void ApplyPlayerCollision()
    {
        if (_playerBody == null || PlayerEntityId == 0)
        {
            return;
        }
        if (!World.TryGet<Position>(PlayerEntityId, out var pos))
        {
            return;
        }

        // On the campaign terrain the height field is the authoritative ground altitude:
        // place the body on the ground at its new XZ before resolving collisions. A dash
        // can move many metres in one frame, so keeping the previous Y would leave the
        // body hovering (MoveAndSlide with no vertical velocity does not snap to the ground).
        float groundY = _level != null ? LevelBuilder.GroundHeight(_level, pos.X, pos.Z) : pos.Y;
        _playerBody.GlobalPosition = new Vector3(pos.X, groundY, pos.Z);
        _playerBody.MoveAndSlide();
        var corrected = _playerBody.GlobalPosition;

        ref var ecsPos = ref World.Get<Position>(PlayerEntityId);
        ecsPos.X = corrected.X;
        ecsPos.Z = corrected.Z;
        // The campaign terrain gives the player's altitude from the height field, also
        // after a dash across a slope (never the stale altitude of the previous frame).
        if (_level != null)
        {
            ecsPos.Y = LevelBuilder.GroundHeight(_level, ecsPos.X, ecsPos.Z);
        }
    }

    /// <summary>Snaps every non-player character onto the campaign terrain height field.</summary>
    private void SnapEntitiesToGround()
    {
        if (_level == null)
        {
            return;
        }
        Heightfield field = TerrainCache.Get(_level);
        foreach (var (entity, _) in World.Query<Position>())
        {
            if (entity == PlayerEntityId)
            {
                continue;
            }
            ref var pos = ref World.Get<Position>(entity);
            float ground = field.HeightAtWorld(pos.X, pos.Z);
            pos.Y = ground;
        }
    }

    private void SyncVisuals()
    {
        foreach (var (entity, health) in World.Query<Health>())
        {
            if (!_visuals.TryGetValue(entity, out var visual) || visual is not Node3D visualNode)
            {
                continue;
            }
            if (!World.TryGet<Position>(entity, out var pos))
            {
                pos = new Position(visualNode.Position.X, visualNode.Position.Y, visualNode.Position.Z);
            }
            float yaw = World.TryGet<Rotation>(entity, out var rotation) ? rotation.Yaw : 0f;
            bool moving = World.TryGet<Velocity>(entity, out var velocity) && velocity.X * velocity.X + velocity.Z * velocity.Z > 0.01f;
            float attackWindow = TunerSettingsStore.Current.AttackLockout;
            bool attacking = World.TryGet<MeleeAttack>(entity, out var attack) && attack.CooldownRemaining > attack.Cooldown - attackWindow && attack.CooldownRemaining > 0f && !health.Dead;
            if (World.TryGet<AttackStyleComponent>(entity, out var style))
            {
                visual.SetAttackStyle(style.Style);
            }
            bool dashing = World.TryGet<DashState>(entity, out var dashState) && dashState.BoostRemaining > 0f;
            // Real horizontal ground speed, used to sync the locomotion animation (foot plants).
            float speed = World.TryGet<Velocity>(entity, out var vel) ? MathF.Sqrt(vel.X * vel.X + vel.Z * vel.Z) : 0f;
            visual.Sync(pos, yaw, health.Current, health.Max, health.Dead, moving, attacking, dashing, _frameDelta, speed);
        }

        SyncTargetRing();
    }

    /// <summary>Marks the player's current target with a red ring on the ground.</summary>
    private void SyncTargetRing()
    {
        int target = 0;
        if (PlayerEntityId != 0
            && World.TryGet<Aggro>(PlayerEntityId, out var aggro)
            && aggro.Target != 0
            && World.Has<Health>(aggro.Target)
            && !World.Get<Health>(aggro.Target).Dead
            && World.Has<Position>(aggro.Target))
        {
            target = aggro.Target;
        }

        if (target == 0)
        {
            if (_targetRing != null)
            {
                _targetRing.Visible = false;
            }
            return;
        }

        if (_targetRing == null)
        {
            var material = new StandardMaterial3D
            {
                AlbedoColor = new Color(1f, 0.25f, 0.2f, 0.9f),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                NoDepthTest = false,
            };
            _targetRing = new MeshInstance3D
            {
                Name = "TargetRing",
                Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1.05f, Rings = 32, RingSegments = 8 },
                MaterialOverride = material,
            };
            _effectsRoot.AddChild(_targetRing);
        }

        var targetPos = World.Get<Position>(target);
        _targetRing.Visible = true;
        _targetRing.GlobalPosition = new Vector3(targetPos.X, LevelBuilder.GroundHeight(_level, targetPos.X, targetPos.Z) + 0.05f, targetPos.Z);
        _targetRing.Rotation = Vector3.Zero;
    }

    private void OnEntityRemoved(int entity)
    {
        if (_visuals.Remove(entity, out var visual) && visual is Node node)
        {
            node.QueueFree();
        }
    }

    private void OnHitLanded(int attacker, int victim, float damage)
    {
        if (_visuals.TryGetValue(victim, out var visual))
        {
            visual.FlashHit();
        }

        // Feedback at the victim's head: floating number + impact sparks + thud.
        if (!World.TryGet<Position>(victim, out var victimPos))
        {
            return;
        }
        var point = new Vector3(victimPos.X, victimPos.Y + 2.0f, victimPos.Z);
        bool victimIsPlayerSide = World.Has<PlayerTag>(victim) || World.Has<PartyMember>(victim);
        Color numberColor = victimIsPlayerSide ? new Color(1f, 0.35f, 0.3f) : new Color(1f, 0.92f, 0.45f);
        // Ranged / magic hits fly a visible projectile from the attacker to the victim and
        // burst on arrival; melee hits spark at once at the contact point.
        bool ranged = false;
        AttackStyleComponent style = default;
        Position attackerPos = default;
        if (World.TryGet<AttackStyleComponent>(attacker, out style)
            && style.Style != AttackStyle.Melee
            && World.TryGet<Position>(attacker, out attackerPos))
        {
            ranged = true;
        }
        if (ranged)
        {
            var from = new Vector3(attackerPos.X, attackerPos.Y + 1.4f, attackerPos.Z);
            bool orb = style.Style == AttackStyle.Magic;
            Color projectileColor = orb ? new Color(0.55f, 0.75f, 1f) : new Color(1f, 0.8f, 0.35f);
            Projectile.Spawn(_effectsRoot, from, point, projectileColor, orb: orb, onArrived: () =>
            {
                FloatingText.Spawn(_effectsRoot, point, $"{(int)MathF.Round(damage)}", numberColor, 1f);
                HitEffect.Spawn(_effectsRoot, point, numberColor, big: damage >= 10f);
                _audio?.PlayHit();
            });
        }
        else
        {
            FloatingText.Spawn(_effectsRoot, point, $"{(int)MathF.Round(damage)}", numberColor, 1f);
            HitEffect.Spawn(_effectsRoot, point, numberColor, big: damage >= 10f);
            _audio?.PlayHit();
        }

        // Small knockback streak: the victim's health bar is already flashing.
        _ = attacker;
    }

    private void OnRegenerationCast(int caster, int target, float perSecond)
    {
        // Nature magic: a green orb flies from the caster to the healed ally.
        if (!World.TryGet<Position>(caster, out var casterPos) || !World.TryGet<Position>(target, out var targetPos))
        {
            return;
        }
        var from = new Vector3(casterPos.X, casterPos.Y + 1.4f, casterPos.Z);
        var point = new Vector3(targetPos.X, targetPos.Y + 2.0f, targetPos.Z);
        Color healColor = new Color(0.35f, 0.95f, 0.5f);
        Projectile.Spawn(_effectsRoot, from, point, healColor, orb: true, onArrived: () =>
        {
            FloatingText.Spawn(_effectsRoot, point, $"+{(int)MathF.Round(perSecond)}/s", healColor, 1f);
            HitEffect.Spawn(_effectsRoot, point, healColor, big: false);
        });
    }

    private void OnEnemyDied(int victim, int killer)
    {
        _ = victim;
        _ = killer;
        // Next wave is started by Main when the HUD reports WaveCleared with a short delay.
    }

    // ------------------------------------------------------------------
    // Queries used by the HUD / camera
    // ------------------------------------------------------------------
    public Vector3 GetPlayerPosition()
    {
        if (PlayerEntityId != 0 && World.TryGet<Position>(PlayerEntityId, out var p))
        {
            return new Vector3(p.X, p.Y, p.Z);
        }
        return Vector3.Zero;
    }

    public Vector3 GetPlayerAimPoint()
    {
        if (PlayerEntityId != 0
            && World.TryGet<Aggro>(PlayerEntityId, out var aggro)
            && aggro.Target != 0
            && World.TryGet<Position>(aggro.Target, out var target))
        {
            return new Vector3(target.X, target.Y, target.Z);
        }
        return GetPlayerPosition();
    }

    public bool TryGetHealth(int entity, out Health health) => World.TryGet<Health>(entity, out health);

    public bool TryGetProgression(int entity, out Progression progression) =>
        World.TryGet<Progression>(entity, out progression);

    public bool TryGetAggro(int entity, out Aggro aggro) => World.TryGet<Aggro>(entity, out aggro);

    /// <summary>Locks the player's auto-target onto a specific enemy (click-to-target).</summary>
    public void SetPlayerTarget(int target)
    {
        if (PlayerEntityId == 0 || target == 0)
        {
            return;
        }
        if (!World.Has<Health>(target) || World.Get<Health>(target).Dead || !World.Has<Position>(target))
        {
            return;
        }
        if (World.TryGet<Aggro>(PlayerEntityId, out _))
        {
            World.Get<Aggro>(PlayerEntityId).Target = target;
        }
    }

    /// <summary>Maps a screen-space click to the closest enemy entity, or 0 if none is hit.</summary>
    public int PickEnemyAtScreenPoint(Vector2 screenPoint, Camera3D camera)
    {
        Vector3 origin = camera.ProjectRayOrigin(screenPoint);
        Vector3 direction = camera.ProjectRayNormal(screenPoint);
        int best = 0;
        float bestDistance = 6f; // generous click radius in metres

        foreach (var (entity, _) in World.Query<EnemyTag>())
        {
            if (!World.Has<Position>(entity) || !World.Has<Health>(entity) || World.Get<Health>(entity).Dead)
            {
                continue;
            }
            var pos = World.Get<Position>(entity);
            var center = new Vector3(pos.X, pos.Y + 1f, pos.Z);
            // Distance from the ray to the enemy's chest.
            Vector3 toCenter = center - origin;
            float along = toCenter.Dot(direction);
            if (along < 0f)
            {
                continue;
            }
            float perpendicular = (toCenter - direction * along).Length();
            if (perpendicular < bestDistance)
            {
                bestDistance = perpendicular;
                best = entity;
            }
        }
        return best;
    }

    /// <summary>True when the player has a live enemy in melee range and is attacking it.</summary>
    public bool PlayerInCombat
    {
        get
        {
            if (PlayerEntityId == 0 || !World.TryGet<Aggro>(PlayerEntityId, out var aggro))
            {
                return false;
            }
            int target = aggro.Target;
            if (target == 0 || !World.Has<Health>(target) || World.Get<Health>(target).Dead)
            {
                return false;
            }
            var self = World.Get<Position>(PlayerEntityId);
            var other = World.Get<Position>(target);
            return Geometry.DistanceXZ(self, other) <= World.Get<MeleeAttack>(PlayerEntityId).Range;
        }
    }

    public int CountAliveEnemies()
    {
        int count = 0;
        foreach (var (entity, health) in World.Query<Health>())
        {
            if (!health.Dead && World.Has<EnemyTag>(entity))
            {
                count++;
            }
        }
        return count;
    }
}
