using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Headless check of the Space dash: one dash per press (edge), the player moves much
/// further than walking, and the cooldown blocks a second dash until it expires.
/// </summary>
public sealed partial class DashTest : Node
{
    private int _frame;
    private int _failures;
    private KeyboardInput _keyboard = null!;
    private GameSession _session = null!;
    private Vector3 _beforeDash;
    private float _walked;

    public override void _Ready()
    {
        _keyboard = new KeyboardInput { Name = "KeyboardInput" };
        AddChild(_keyboard);

        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        _session = GameSession.Create(content, "dash", null);
        AddChild(_session);
        _session.SetProcess(false);
    }

    public override void _Process(double delta)
    {
        _frame++;
        switch (_frame)
        {
            case 2:
                // Walk forward for 0.25 s to measure normal speed.
                _session.SetPlayerIntent(new Vector3(0f, 0f, 1f), true);
                for (int i = 0; i < 15; i++)
                {
                    _session.Advance(1f / 60f);
                    _keyboard._Process(1.0 / 60.0);
                }
                _walked = _session.GetPlayerPosition().Length();
                Check("walking moves the player", _walked > 0.5f);
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Space, Keycode = Key.Space, Pressed = true });
                break;

            case 4:
                Check("Space press reported once", _keyboard.DashPressed);
                Check("dash starts", _session.TryDash(new Vector3(0f, 0f, 1f)));
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Space, Keycode = Key.Space, Pressed = false });
                _beforeDash = _session.GetPlayerPosition();
                for (int i = 0; i < 20; i++)
                {
                    _session.Advance(1f / 60f);
                }
                float dashDistance = _session.GetPlayerPosition().DistanceTo(_beforeDash);
                Check($"dash covers more than a walk frame (dash={dashDistance:0.00} m)", dashDistance > 1.5f);
                // The dash distance matches the Roll clip's ground distance (scaled to the
                // outfit; the player wears the Peasant outfit at scale 1.16).
                float expectedRoll = DashRules.RollDistance(1.16f);
                Check($"dash distance matches the roll animation (~{expectedRoll:0.0} m, got {dashDistance:0.00} m)",
                    MathF.Abs(dashDistance - expectedRoll) < 0.6f);
                // Second dash is refused during cooldown.
                Check("second dash blocked by cooldown", !_session.TryDash(new Vector3(0f, 0f, 1f)));
                Check("cooldown reported to HUD", _session.PlayerDashCooldown > 0f);
                break;

            case 6:
                // Advance past the cooldown.
                for (int i = 0; i < 170; i++)
                {
                    _session.Advance(1f / 60f);
                }
                Check("cooldown expired", _session.PlayerDashCooldown <= 0f);
                Check("dash available again", _session.TryDash(new Vector3(1f, 0f, 0f)));
                GD.Print(_failures == 0 ? "[dashtest] OK" : $"[dashtest] FAILED ({_failures})");
                GetTree().Quit(_failures == 0 ? 0 : 1);
                break;
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[dashtest] PASS {what}" : $"[dashtest] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
