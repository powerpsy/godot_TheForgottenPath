using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Checks that ranged and magic hits spawn a visible Projectile (which flies and bursts) and
/// that a melee hit does not. Drives a real session headless.
/// </summary>
public partial class ProjectileTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        string path = ProjectSettings.GlobalizePath(GameSession.ContentPath);
        var content = ContentLoader.Load(path);
        var session = GameSession.Create(content, "proj", null);
        AddChild(session);

        // Make the player a ranged attacker and put a monster in range so the session
        // fights for real and the hit triggers the projectile in OnHitLanded.
        session.SetAttackStyle(session.PlayerEntityId, AttackStyle.Ranged);
        Vector3 ppos = session.GetPlayerPosition();
        session.SpawnMonster("mire_crawler", new Vector3(ppos.X + 5f, 0f, ppos.Z));
        int projectileSeen = 0;
        int hits = 0;
        session.Simulation.Combat.HitLanded += (a, v, d) => { hits++; if (hits <= 5) GD.Print($"[projectile] hit attacker={a} style={(session.World.TryGet<AttackStyleComponent>(a, out var sc) ? sc.Style.ToString() : "none")} dmg={d}"); };
        for (int i = 0; i < 2400 && projectileSeen == 0; i++)
        {
            session.Advance(1f / 60f);
            foreach (var node in session.FindChildren("Projectile", "", true, false))
            {
                _ = node;
                projectileSeen = 1;
                GD.Print($"[projectile] spawned at frame {i}");
            }
        }
        GD.Print($"[projectile] hits={hits}");
        Check("ranged/magic attacks spawn a projectile", projectileSeen > 0);

        // Melee hits must NOT spawn a projectile.
        var meleeContent = ContentLoader.Load(path);
        var meleeSession = GameSession.Create(meleeContent, "projmelee", null);
        AddChild(meleeSession);
        // Everyone melee so no ranged companion projectile can appear.
        foreach (var (entity, _) in meleeSession.World.Query<AttackStyleComponent>())
        {
            meleeSession.SetAttackStyle(entity, AttackStyle.Melee);
        }
        Vector3 mpos = meleeSession.GetPlayerPosition();
        meleeSession.SpawnMonster("mire_crawler", new Vector3(mpos.X + 1.5f, 0f, mpos.Z));
        bool meleeProjectile = false;
        int meleeHits = 0;
        meleeSession.Simulation.Combat.HitLanded += (a, v, d) => meleeHits++;
        for (int i = 0; i < 300 && !meleeProjectile; i++)
        {
            meleeSession.Advance(1f / 60f);
            foreach (var node in meleeSession.FindChildren("Projectile", "", true, false))
            {
                _ = node;
                meleeProjectile = true;
            }
        }
        GD.Print($"[projectile] melee hits={meleeHits}");
        Check("melee hit happened", meleeHits > 0);
        Check("melee hit spawns no projectile", !meleeProjectile);

        // A projectile spawned directly must exist, move, then free itself on arrival.
        var root = new Node3D();
        AddChild(root);
        var proj = Projectile.Spawn(root, new Vector3(0, 1.4f, 0), new Vector3(0, 1.4f, 3), Colors.Orange, orb: false, onArrived: () => { });
        Check("projectile node created", proj != null && proj.IsInsideTree());
        Vector3 before = proj!.Position;
        for (int i = 0; i < 30; i++)
        {
            proj._Process(1.0 / 60.0);
        }
        Check("projectile moved toward target", proj.Position.DistanceTo(before) > 0.1f);
        bool arrived = false;
        for (int i = 0; i < 60; i++)
        {
            if (GodotObject.IsInstanceValid(proj) && !proj.IsQueuedForDeletion())
            {
                proj._Process(1.0 / 60.0);
            }
            else
            {
                arrived = true;
                break;
            }
        }
        Check("projectile completes and queues free", arrived || !GodotObject.IsInstanceValid(proj));

        GD.Print(_failures == 0 ? "[projectile] OK" : $"[projectile] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[projectile] PASS {what}" : $"[projectile] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
