using System;

namespace ArannaLike.Core;

/// <summary>
/// Character attributes: strength (melee), dexterity (ranged), intelligence (magic) and
/// movement speed (metres per second, see <see cref="CharacterRules.MoveSpeed"/>).
/// </summary>
public struct Attributes : IComponent
{
    public int Strength;
    public int Dexterity;
    public int Intelligence;
    /// <summary>Points of movement speed; each point adds <see cref="CharacterRules.MovementSpeedPerPoint"/> m/s.</summary>
    public int MovementSpeed;
}

/// <summary>Skills trained by use and raised on level-up.</summary>
public struct Skills : IComponent
{
    public int Melee;
    public int Ranged;
    public int DamageDealt;
    public int Armor;
    public int NatureMagic;
    public int AttackMagic;
}

/// <summary>Which attack style the character uses.</summary>
public enum AttackStyle
{
    Melee = 0,
    Ranged = 1,
    Magic = 2,
    /// <summary>Nature magic: casts a regeneration heal on the most injured ally instead of attacking.</summary>
    Nature = 3,
}

/// <summary>Current attack choice and whether the owner already spent this level's points.</summary>
public struct AttackStyleComponent : IComponent
{
    public AttackStyle Style;
}

public static class CharacterRules
{
    /// <summary>Melee range. Ranged and magic use <see cref="RangedRange"/>.</summary>
    public const float MeleeRange = 2.0f;
    public const float RangedRange = 12f;

    public static float RangeFor(AttackStyle style) => style == AttackStyle.Melee ? MeleeRange : RangedRange;

    public static int SkillFor(AttackStyle style, Skills skills) => style switch
    {
        AttackStyle.Melee => skills.Melee,
        AttackStyle.Ranged => skills.Ranged,
        AttackStyle.Nature => skills.NatureMagic,
        _ => skills.AttackMagic,
    };

    public static float BaseDamageMin(AttackStyle style, Attributes a, Skills s) => style switch
    {
        AttackStyle.Melee => 5f + a.Strength * 1.5f + s.Melee * 0.8f,
        AttackStyle.Ranged => 4f + a.Dexterity * 1.4f + s.Ranged * 0.8f,
        AttackStyle.Nature => 0f,
        _ => 4f + a.Intelligence * 1.5f + s.AttackMagic * 0.8f,
    };

    public static float BaseDamageMax(AttackStyle style, Attributes a, Skills s) => style switch
    {
        AttackStyle.Melee => 8f + a.Strength * 2.0f + s.Melee * 1.1f,
        AttackStyle.Ranged => 7f + a.Dexterity * 1.9f + s.Ranged * 1.1f,
        AttackStyle.Nature => 0f,
        _ => 7f + a.Intelligence * 2.0f + s.AttackMagic * 1.1f,
    };

    /// <summary>Seconds a regeneration spell keeps ticking on its target.</summary>
    public const float RegenerationDuration = 4f;

    /// <summary>Health per second restored by a regeneration spell (scales with NatureMagic and Intelligence).</summary>
    public static float RegenerationPerSecond(Attributes a, Skills s) => 2f + s.NatureMagic * 0.6f + a.Intelligence * 0.25f;

    /// <summary>Armor scales with the Armor skill; reduces incoming damage by a fraction.</summary>
    public static float DamageReduction(Skills s) => MathF.Min(0.6f, s.Armor * 0.03f);

    /// <summary>
    /// Seconds between two attacks for party characters. One full turn of the HUD attack
    /// ring equals this duration.
    /// </summary>
    public const float AttackCooldownSeconds = 1.5f;

    public static float AttackCooldown(AttackStyle style) => AttackCooldownSeconds;

    /// <summary>Base walking speed (m/s) of a character with no speed points.</summary>
    public const float BaseMoveSpeed = 4.5f;

    /// <summary>Metres per second gained per point of the MovementSpeed attribute.</summary>
    public const float MovementSpeedPerPoint = 0.05f;

    /// <summary>Movement speed in m/s derived from the character's MovementSpeed attribute.</summary>
    public static float MoveSpeed(Attributes a) => BaseMoveSpeed + a.MovementSpeed * MovementSpeedPerPoint;

    /// <summary>True when the character has points to spend.</summary>
    public static bool CanSpend(Progression p) => p.UnspentAttributePoints > 0 || p.UnspentSkillPoints > 0;
}
