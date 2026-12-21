using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>Headless check for the camera follow lag: trailing but converging, player on screen.</summary>
public sealed partial class CameraLagTest : Node
{
    private int _failures;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        var session = GameSession.Create(content, "cam", null);
        AddChild(session);
        // Deterministic: drive both nodes manually instead of the engine's frame loop.
        session.SetProcess(false);

        var cam = new Camera3D { Fov = 62f };
        AddChild(cam);
        cam.Current = true;

        var rig = new CameraRig { Name = "Rig", Target = session, Session = session };
        AddChild(rig);
        rig.SetProcess(false);

        // Player moves at 4.5 m/s for 1 s while the rig follows.
        session.SetPlayerIntent(new Vector3(1f, 0f, 0f), true);
        for (int i = 0; i < 60; i++)
        {
            rig._Process(1.0 / 60.0);
            session.Advance(1f / 60f);
        }

        var player = session.GetPlayerPosition();
        var camera = rig.Camera;
        Vector2 screen = camera.UnprojectPosition(player);

        float lagDistance = (new Vector3(rig.GlobalPosition.X, 0f, rig.GlobalPosition.Z)
                             - new Vector3(player.X, 0f, player.Z)).Length();
        GD.Print($"[camlag] player={player.X:0.00},{player.Z:0.00} pivot={rig.GlobalPosition.X:0.00},{rig.GlobalPosition.Z:0.00} lag={lagDistance:0.00}m screen={screen}");

        Check("camera trails behind the moving player", lagDistance > 0.15f);
        Check("trail stays bounded (camera catches up)", lagDistance < 2.5f);
        Check("player stays on screen", screen.X > 0f && screen.X < 1280f && screen.Y > 0f && screen.Y < 720f);

        // Player stops: the camera should converge back onto the player.
        session.SetPlayerIntent(Vector3.Zero, false);
        for (int i = 0; i < 120; i++)
        {
            rig._Process(1.0 / 60.0);
            session.Advance(1f / 60f);
        }
        var stopped = session.GetPlayerPosition();
        float settled = (new Vector3(rig.GlobalPosition.X, 0f, rig.GlobalPosition.Z)
                         - new Vector3(stopped.X, 0f, stopped.Z)).Length();
        GD.Print($"[camlag] settled lag={settled:0.000}m");
        Check("camera settles on the player after stopping", settled < 0.2f);

        GD.Print(_failures == 0 ? "[camlag] OK" : $"[camlag] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[camlag] PASS {what}" : $"[camlag] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
