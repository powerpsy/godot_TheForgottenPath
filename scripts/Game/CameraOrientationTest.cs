using System;
using Godot;

namespace ArannaLike;

/// <summary>
/// Q/E orbit direction: the effect is reversed compared to the old behaviour — holding Q
/// increases the camera yaw (the world turns the other way), holding E decreases it.
/// </summary>
public sealed partial class CameraOrientationTest : Node
{
    private KeyboardInput _keyboard = null!;
    private CameraRig _rig = null!;
    private int _frame;
    private int _failures;
    private float _yawBeforeQ;
    private float _yawBeforeE;

    public override void _Ready()
    {
        _keyboard = new KeyboardInput { Name = "KeyboardInput" };
        AddChild(_keyboard);
        _rig = new CameraRig { Name = "CameraRig", Keyboard = _keyboard };
        AddChild(_rig);
    }

    public override void _Process(double delta)
    {
        _frame++;
        switch (_frame)
        {
            case 2:
                _yawBeforeQ = _rig.CameraYaw;
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Q, Keycode = Key.Q, Pressed = true });
                break;
            case 12:
                Check("Q increases the camera yaw (reversed)", _rig.CameraYaw > _yawBeforeQ + 0.01f);
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Q, Keycode = Key.Q, Pressed = false });
                break;
            case 20:
                _yawBeforeE = _rig.CameraYaw;
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.E, Keycode = Key.E, Pressed = true });
                break;
            case 30:
                Check("E decreases the camera yaw (opposite way)", _rig.CameraYaw < _yawBeforeE - 0.01f);
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.E, Keycode = Key.E, Pressed = false });
                GD.Print(_failures == 0 ? "[cameraorient] OK" : $"[cameraorient] FAILED ({_failures})");
                GetTree().Quit(_failures == 0 ? 0 : 1);
                break;
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[cameraorient] PASS {what}" : $"[cameraorient] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
