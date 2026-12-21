using System;
using System.Collections.Generic;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>Headless smoke test: builds a session without rendering and checks the core invariants.</summary>
public sealed partial class SmokeTest : Node
{
    public override void _Ready()
    {
        int failures = 0;

        string path = ProjectSettings.GlobalizePath(GameSession.ContentPath);
        var content = ContentLoader.Load(path);
        content.Validate();
        GD.Print($"[smoke] content '{content.Content.Id}' loaded, {content.Monsters.Count} monsters, {content.Curves.Count} curve entries");

        var session = GameSession.Create(content, "smoke", null);
        AddChild(session);

        // The 192x144 map spreads the wave's spawns over ~200 m and a river separates some of
        // them from the start; bring the spawned monsters near the party so the smoke test
        // exercises combat deterministically on any map layout.
        Vector3 start = session.GetPlayerPosition();
        int brought = 0;
        foreach (var (entity, _) in session.World.Query<EnemyTag>())
        {
            brought++;
            float angle = brought * 2.399f; // golden angle spread
            float radius = 4f + (brought % 3) * 1.5f;
            session.World.Get<Position>(entity) = new Position(
                start.X + MathF.Cos(angle) * radius, 0f, start.Z + MathF.Sin(angle) * radius);
        }

        // Run up to 90 s of game time (the large map spreads the wave over 192 m). The player
        // is driven like a human would: walk toward the nearest enemy (camera-relative).
        bool cleared = false;
        var playerHealth = default(Health);
        var progression = default(Progression);
        for (int i = 0; i < 5400; i++)
        {
            DrivePlayerTowardTarget(session);
            session.Advance(1f / 60f);
            session.World.TryGet<Health>(session.PlayerEntityId, out playerHealth);
            session.World.TryGet<Progression>(session.PlayerEntityId, out progression);
            if (session.WaveCleared)
            {
                cleared = true;
                break;
            }
            if (playerHealth.Dead)
            {
                break;
            }
        }

        int alive = session.CountAliveEnemies();
        GD.Print($"[smoke] player hp {playerHealth.Current:0}/{playerHealth.Max:0}, level {progression.Level}, xp {progression.Experience}, enemies alive {alive}, wave {session.Wave}, cleared={cleared}");

        if (!session.World.Has<Health>(session.PlayerEntityId))
        {
            GD.PushError("[smoke] player has no health component");
            failures++;
        }
        if (!session.World.Has<Progression>(session.PlayerEntityId))
        {
            GD.PushError("[smoke] player has no progression component");
            failures++;
        }
        if (playerHealth.Current < 0f)
        {
            GD.PushError("[smoke] player health went negative");
            failures++;
        }
        if (!cleared && !playerHealth.Dead)
        {
            GD.PushError("[smoke] wave neither cleared nor player dead after 90 s");
            failures++;
        }
        if (cleared && progression.Experience <= 0 && progression.Level == 1)
        {
            GD.PushError("[smoke] wave cleared but no experience granted");
            failures++;
        }

        GD.Print(failures == 0 ? "[smoke] OK" : $"[smoke] FAILED ({failures})");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }

    /// <summary>Simulates holding WASD toward the current target: sets the manual intent.</summary>
    private static void DrivePlayerTowardTarget(GameSession session)
    {
        int player = session.PlayerEntityId;
        if (!session.World.TryGet<Position>(player, out var self))
        {
            session.SetPlayerIntent(Vector3.Zero, false);
            return;
        }
        if (!session.World.TryGet<Aggro>(player, out var aggro) || aggro.Target == 0
            || !session.World.TryGet<Position>(aggro.Target, out var target))
        {
            session.SetPlayerIntent(Vector3.Zero, false);
            return;
        }
        float dx = target.X - self.X;
        float dz = target.Z - self.Z;
        float length = MathF.Sqrt(dx * dx + dz * dz);
        if (length < 0.01f)
        {
            session.SetPlayerIntent(Vector3.Zero, false);
            return;
        }
        session.SetPlayerIntent(new Vector3(dx / length, 0f, dz / length), true);
    }
}
