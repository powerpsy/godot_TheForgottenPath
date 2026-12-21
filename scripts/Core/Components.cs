namespace ArannaLike.Core;

/// <summary>Marker for structs stored in the <see cref="EcsWorld"/>.</summary>
public interface IComponent
{
}

/// <summary>World-space position in metres.</summary>
public struct Position : IComponent
{
    public float X;
    public float Y;
    public float Z;

    public Position(float x, float y, float z)
    {
        X = x;
        Y = y;
        Z = z;
    }
}

/// <summary>Yaw in radians around +Y. 0 faces +Z.</summary>
public struct Rotation : IComponent
{
    public float Yaw;

    public Rotation(float yaw) => Yaw = yaw;
}

/// <summary>Movement velocity in metres per second on the XZ plane.</summary>
public struct Velocity : IComponent
{
    public float X;
    public float Z;

    public Velocity(float x, float z)
    {
        X = x;
        Z = z;
    }
}

/// <summary>Tags the entity controlled by the player.</summary>
public struct PlayerTag : IComponent
{
}

/// <summary>Tags entities that belong to a party (the player and its companions).</summary>
public struct PartyMember : IComponent
{
    /// <summary>Index inside the party; 0 is the leader (the player).</summary>
    public int Slot;
}

/// <summary>Tags hostile entities.</summary>
public struct EnemyTag : IComponent
{
}

/// <summary>Health points and basic attacker stats.</summary>
public struct Health : IComponent
{
    public float Current;
    public float Max;

    /// <summary>Game-over / destroy flag; the entity is removed by the cleanup system.</summary>
    public bool Dead;
}

/// <summary>Heal-over-time applied by a Nature magic regeneration spell.</summary>
public struct Regeneration : IComponent
{
    /// <summary>Health restored per second.</summary>
    public float PerSecond;

    /// <summary>Seconds the regeneration keeps ticking.</summary>
    public float Remaining;
}

/// <summary>Timed close-combat attack stats.</summary>
public struct MeleeAttack : IComponent
{
    public float Range;
    public float Cooldown;
    public float CooldownRemaining;
    public float DamageMin;
    public float DamageMax;
}

/// <summary>Target acquisition and chasing.</summary>
public struct Aggro : IComponent
{
    public int Target;
    public float DetectionRange;
    public bool HostileToPlayer;
}

/// <summary>Movement speed in metres per second.</summary>
public struct MoveSpeed : IComponent
{
    public float Value;
}

/// <summary>Rewards given when this entity dies.</summary>
public struct ExperienceReward : IComponent
{
    public int Amount;
}

/// <summary>Player progression: skill-based levelling, intentionally simple in M0.</summary>
public struct Progression : IComponent
{
    public int Level;
    public int Experience;
    public int ExperienceToNext;

    /// <summary>Points gained on level-up (1 attribute + 1 skill per level), spent in the inventory.</summary>
    public int UnspentAttributePoints;
    public int UnspentSkillPoints;
}

/// <summary>Knockback + stun applied by a successful hit. The victim cannot attack while stunned.</summary>
public struct Stunned : IComponent
{
    /// <summary>Remaining knockback velocity in metres per second on XZ.</summary>
    public float KnockX;
    public float KnockZ;

    /// <summary>Remaining stun seconds; cannot attack until it reaches 0.</summary>
    public float Remaining;
}

/// <summary>Flavour: display name shown in the HUD.</summary>
public struct DisplayName : IComponent
{
    public string Value;
}
