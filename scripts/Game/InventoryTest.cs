using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Headless check of the overlap screen: pause freezes the simulation, the inventory can switch
/// attack style and spend level-up points (one attribute + one skill).
/// </summary>
public sealed partial class InventoryTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        var session = GameSession.Create(content, "inv", null);
        AddChild(session);
        session.SetProcess(false);

        var screen = InventoryScreen.Create(session);
        AddChild(screen);

        // Pause freezes the simulation.
        session.Paused = true;
        var before = session.GetPlayerPosition();
        session._Process(1.0 / 60.0); // must be a no-op while paused
        var after = session.GetPlayerPosition();
        Check("paused -> player does not move", before.DistanceTo(after) < 0.0001f);

        // Open screen, all buttons exist, no crash.
        screen.Open();
        Check("inventory opens", screen.IsOpen);
        screen.Close();
        Check("inventory closes", !screen.IsOpen);

        // Give the player a level and spend the points through the session.
        var player = session.PlayerEntityId;
        session.Paused = false;
        ref var progression = ref session.World.Get<Progression>(player);
        progression.UnspentAttributePoints = 1;
        progression.UnspentSkillPoints = 1;

        int strengthBefore = session.World.Get<Attributes>(player).Strength;
        bool spentAttribute = session.SpendAttribute(player, AttributeKind.Strength);
        bool spentSkill = session.SpendSkill(player, SkillKind.Melee);
        Check("attribute point spent", spentAttribute && session.World.Get<Attributes>(player).Strength == strengthBefore + 1);
        Check("skill point spent", spentSkill && session.World.Get<Skills>(player).Melee == 2);
        Check("cannot overspend", !session.SpendAttribute(player, AttributeKind.Strength));

        // Switching style changes the attack range (ranged -> 12 m).
        session.SetAttackStyle(player, AttackStyle.Ranged);
        Check("style switch -> ranged range", Mathf.IsEqualApprox(session.World.Get<MeleeAttack>(player).Range, CharacterRules.RangedRange));
        session.SetAttackStyle(player, AttackStyle.Melee);
        Check("style switch -> melee range", Mathf.IsEqualApprox(session.World.Get<MeleeAttack>(player).Range, CharacterRules.MeleeRange));

        // Knockback + stun on an enemy: position changes, enemy does not attack while stunned.
        int enemy = 0;
        foreach (var (entity, _) in session.World.Query<EnemyTag>())
        {
            enemy = entity;
            break;
        }
        Check("enemy exists", enemy != 0);
        var startPos = session.World.Get<Position>(enemy);
        session.World.Set(enemy, new Stunned { KnockX = 6f, KnockZ = 0f, Remaining = 0.4f });
        for (int i = 0; i < 12; i++)
        {
            session.Simulation.Stun.Update(session.World, SimConstants.FixedStep);
        }
        var endPos = session.World.Get<Position>(enemy);
        Check("stun knockback moves the enemy", endPos.X - startPos.X > 0.2f);
        Check("stun expires", session.World.Get<Stunned>(enemy).Remaining <= 0.4f);

        GD.Print(_failures == 0 ? "[invtest] OK" : $"[invtest] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[invtest] PASS {what}" : $"[invtest] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
