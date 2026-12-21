using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Headless check of the attack ring semantics: one full turn of the ring equals the
/// cooldown between two attacks (1.5 s) and the timer runs continuously; an attack fires
/// whenever the ring is full and a target is in range, then the ring restarts from 0.
/// </summary>
public sealed partial class PartyPanelTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        var session = GameSession.Create(content, "panel", null);
        AddChild(session);
        session.SetProcess(false);

        var party = session.GetPartyPanel();
        Check("4 party members listed", party.Count == 4);
        Check("first is leader", party.Count > 0 && party[0].IsLeader && party[0].Name == "Aryn");
        Check("models mapped", party.Count > 0 && !string.IsNullOrEmpty(party[0].ModelPath));

        int player = session.PlayerEntityId;
        // Keep the other monsters far away so only the scripted target matters.
        foreach (var (entity, _) in session.World.Query<EnemyTag>())
        {
            var p = session.World.Get<Position>(entity);
            p.X = -30f;
            p.Z = -30f;
            session.World.Set(entity, p);
        }

        // --- No target: the timer still runs and the ring fills in 1.5 s. ---
        session.World.Get<Aggro>(player).Target = 0;
        var atk = session.World.Get<MeleeAttack>(player);
        Check("cooldown is 1.5 s", Mathf.IsEqualApprox(atk.Cooldown, CharacterRules.AttackCooldownSeconds));
        session.World.Get<MeleeAttack>(player).CooldownRemaining = atk.Cooldown;
        Check("ring starts empty", session.GetPartyPanel()[0].AttackCharge <= 0.01f);

        // Half a cooldown later ~ half a turn, with no enemy anywhere near.
        for (int i = 0; i < 45; i++)
        {
            session.Advance(1f / 60f);
        }
        float half = session.GetPartyPanel()[0].AttackCharge;
        Check($"ring advances without a target (charge={half:0.00})", half > 0.4f && half < 0.6f);

        for (int i = 0; i < 50; i++)
        {
            session.Advance(1f / 60f);
        }
        Check("ring full after one cooldown", session.GetPartyPanel()[0].AttackCharge >= 0.999f);

        // --- A target in range: the attack fires immediately (ring full) and restarts. ---
        session.SpawnMonster("mire_brute", new Vector3(2f, 0f, 0f));
        int enemy = 0;
        foreach (var (entity, _) in session.World.Query<EnemyTag>())
        {
            if (entity != player)
            {
                enemy = entity;
            }
        }
        // The freshly spawned monster is the last one created with a position near the player.
        foreach (var (entity, _) in session.World.Query<EnemyTag>())
        {
            var p = session.World.Get<Position>(entity);
            if (Mathf.Abs(p.X) <= 3f)
            {
                enemy = entity;
            }
        }
        session.World.Get<Health>(enemy).Current = 5000f;
        session.World.Get<Health>(enemy).Max = 5000f;
        // Isolate the test: companions stay far and never target the dummy.
        foreach (var (member, comp) in session.World.Query<PartyMember>())
        {
            if (member == player)
            {
                continue;
            }
            ref var mp = ref session.World.Get<Position>(member);
            mp.X = -25f + comp.Slot;
            mp.Z = -25f;
            session.World.Get<Aggro>(member).DetectionRange = 0.5f;
        }
        ref var pos = ref session.World.Get<Position>(player);
        var epos = session.World.Get<Position>(enemy);
        pos.X = epos.X - 1.2f;
        pos.Z = epos.Z;
        session.World.Get<Aggro>(player).Target = enemy;

        float before = session.World.Get<Health>(enemy).Current;
        session.Advance(1f / 60f);
        Check("attack fires as soon as a target is in range with a full ring", session.World.Get<Health>(enemy).Current < before);
        float afterHit = session.GetPartyPanel()[0].AttackCharge;
        Check($"ring restarted after the attack (charge={afterHit:0.00})", afterHit < 0.1f);

        // Continuous combat: another hit after one full turn (1.5 s), i.e. one attack every 1.5 s.
        float hpBeforeSecond = session.World.Get<Health>(enemy).Current;
        int frames = 0;
        int hits = 0;
        while (frames < 200)
        {
            float hpNow = session.World.Get<Health>(enemy).Current;
            session.Advance(1f / 60f);
            frames++;
            if (session.World.Get<Health>(enemy).Current < hpNow)
            {
                hits++;
                break;
            }
        }
        Check($"second attack lands after one ring turn ({frames} frames)", hits == 1 && frames > 80 && frames <= 95);

        // --- Enemy killed: the ring finishes its turn and the next attack is ready at once. ---
        session.World.Get<Health>(enemy).Current = 1f;
        for (int i = 0; i < 100 && !session.World.Get<Health>(enemy).Dead; i++)
        {
            session.Advance(1f / 60f);
        }
        Check("enemy killed by the attack", session.World.Get<Health>(enemy).Dead);
        // After the kill the ring keeps filling even without target: wait > 1.5 s.
        for (int i = 0; i < 100; i++)
        {
            session.Advance(1f / 60f);
        }
        Check("ring finished its turn after the kill", session.GetPartyPanel()[0].AttackCharge >= 0.999f);

        // A new enemy appears in range: the (already full) ring lets the attack fire directly.
        session.SpawnMonster("mire_brute", new Vector3(pos.X + 1.2f, 0f, pos.Z));
        int nextEnemy = 0;
        foreach (var (entity, _) in session.World.Query<EnemyTag>())
        {
            var p = session.World.Get<Position>(entity);
            if (!session.World.Get<Health>(entity).Dead && Mathf.Abs(p.X - pos.X) <= 3f)
            {
                nextEnemy = entity;
            }
        }
        session.World.Get<Health>(nextEnemy).Current = 5000f;
        session.World.Get<Health>(nextEnemy).Max = 5000f;
        session.World.Get<Aggro>(player).Target = nextEnemy;
        for (int i = 0; i < 5; i++)
        {
            session.Advance(1f / 60f);
        }
        Check("new enemy hit immediately with a full ring", session.World.Get<Health>(nextEnemy).Current < 5000f);

        // Dash icon state follows the dash cooldown.
        Check("dash ready", session.GetPartyPanel()[0].HasDash && session.GetPartyPanel()[0].DashCooldown <= 0f);
        session.TryDash(new Vector3(1f, 0f, 0f));
        Check("dash on cooldown hides the foot", session.GetPartyPanel()[0].DashCooldown > 0f);

        GD.Print(_failures == 0 ? "[paneltest] OK" : $"[paneltest] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[paneltest] PASS {what}" : $"[paneltest] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
