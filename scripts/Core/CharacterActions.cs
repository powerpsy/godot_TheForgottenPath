using System;

namespace ArannaLike.Core;

/// <summary>
/// Mutations the inventory screen performs on a party member: attack style, spending
/// level-up points, training skills by use. Pure data operations, unit-testable.
/// </summary>
public static class CharacterActions
{
    /// <summary>Spends one unspent attribute point on Strength, Dexterity or Intelligence.</summary>
    public static bool SpendAttribute(ref Progression p, ref Attributes a, AttributeKind kind)
    {
        if (p.UnspentAttributePoints <= 0)
        {
            return false;
        }
        switch (kind)
        {
            case AttributeKind.Strength: a.Strength++; break;
            case AttributeKind.Dexterity: a.Dexterity++; break;
            case AttributeKind.Intelligence: a.Intelligence++; break;
            case AttributeKind.MovementSpeed: a.MovementSpeed++; break;
            default: return false;
        }
        p.UnspentAttributePoints--;
        return true;
    }

    /// <summary>Spends one unspent skill point on a skill.</summary>
    public static bool SpendSkill(ref Progression p, ref Skills s, SkillKind kind)
    {
        if (p.UnspentSkillPoints <= 0)
        {
            return false;
        }
        switch (kind)
        {
            case SkillKind.Melee: s.Melee++; break;
            case SkillKind.Ranged: s.Ranged++; break;
            case SkillKind.DamageDealt: s.DamageDealt++; break;
            case SkillKind.Armor: s.Armor++; break;
            case SkillKind.NatureMagic: s.NatureMagic++; break;
            case SkillKind.AttackMagic: s.AttackMagic++; break;
            default: return false;
        }
        p.UnspentSkillPoints--;
        return true;
    }

    /// <summary>Synchronous attack style change (pressing the style button in the inventory).</summary>
    public static void SetStyle(ref AttackStyleComponent style, AttackStyle newStyle)
    {
        style.Style = newStyle;
    }

    /// <summary>Builds the melee-stats component for an entity from its attributes, skills and style.</summary>
    public static MeleeAttack BuildAttack(AttackStyleComponent style, Attributes attributes, Skills skills) => new()
    {
        Range = CharacterRules.RangeFor(style.Style),
        Cooldown = CharacterRules.AttackCooldown(style.Style),
        DamageMin = CharacterRules.BaseDamageMin(style.Style, attributes, skills),
        DamageMax = CharacterRules.BaseDamageMax(style.Style, attributes, skills),
    };
}

public enum AttributeKind
{
    Strength,
    Dexterity,
    Intelligence,
    MovementSpeed,
}

public enum SkillKind
{
    Melee,
    Ranged,
    DamageDealt,
    Armor,
    NatureMagic,
    AttackMagic,
}
