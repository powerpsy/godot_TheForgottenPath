using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Game speed toggle (`§`): the key cycles normal / +25 / +50 / +75 / +100 %, drives
/// Engine.TimeScale (which scales every delta: simulation, animations, effects) and the
/// HUD shows the current speed. Also checks the process clock really accelerates.
/// </summary>
public partial class SpeedTest : Node
{
    private int _failures;
    private int _phase;
    private int _frames;
    private Main? _main;
    private float _scaledSum;
    private float _normalSum;

    public override void _Ready()
    {
        Engine.TimeScale = 1.0;
        GameSpeedStore.Speed.Reset();
        _main = GD.Load<PackedScene>("res://scenes/Main.tscn").Instantiate<Main>();
        AddChild(_main);
        Check("starts at normal speed", Mathf.IsEqualApprox((float)Engine.TimeScale, 1f));
    }

    private void SendSection()
    {
        var ev = new InputEventKey { Pressed = true, PhysicalKeycode = Key.Section, Keycode = Key.Section };
        _main!._Input(ev);
    }

    public override void _Process(double delta)
    {
        switch (_phase)
        {
            case 0:
                _phase = 1; // one frame for Main._Ready
                break;
            case 1:
                SendSection();
                Check("§ -> +25 %", Mathf.IsEqualApprox((float)Engine.TimeScale, 1.25f));
                SendSection();
                Check("§ -> +50 %", Mathf.IsEqualApprox((float)Engine.TimeScale, 1.5f));
                SendSection();
                Check("§ -> +75 %", Mathf.IsEqualApprox((float)Engine.TimeScale, 1.75f));
                SendSection();
                Check("§ -> +100 %", Mathf.IsEqualApprox((float)Engine.TimeScale, 2f));
                Check("store factor x2", Mathf.IsEqualApprox(GameSpeedStore.Factor, 2f));
                SendSection();
                Check("§ wraps back to normal", Mathf.IsEqualApprox((float)Engine.TimeScale, 1f));
                _phase = 2;
                _frames = 0;
                _normalSum = 0f;
                break;
            case 2:
                _normalSum += (float)delta;
                if (++_frames >= 30)
                {
                    Engine.TimeScale = 2f;
                    _phase = 3;
                    _frames = 0;
                    _scaledSum = 0f;
                }
                break;
            case 3:
                _scaledSum += (float)delta;
                if (++_frames >= 30)
                {
                    float ratio = _scaledSum / Mathf.Max(0.000001f, _normalSum);
                    Check($"process clock runs about twice as fast at x2 (ratio {ratio:0.00})", ratio > 1.3f);
                    Engine.TimeScale = 1.0;
                    GameSpeedStore.Speed.Reset();
                    GD.Print(_failures == 0 ? "[speed] OK" : $"[speed] FAILED ({_failures})");
                    GetTree().Quit(_failures == 0 ? 0 : 1);
                }
                break;
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[speed] PASS {what}" : $"[speed] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
