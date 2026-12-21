using Godot;

namespace ArannaLike;

/// <summary>
/// Headless regression test for the movement keys, driven by real InputEventKey events injected
/// across frames. Verifies: press W walks, release W stops, and the hero never keeps walking
/// after release (the bug that motivated this test).
/// </summary>
public sealed partial class MovementInputTest : Node
{
    private KeyboardInput _keyboard = null!;
    private int _frame;
    private int _failures;
    private bool _pressedWalked;

    public override void _Ready()
    {
        _keyboard = new KeyboardInput { Name = "KeyboardInput" };
        AddChild(_keyboard);
    }

    public override void _Process(double delta)
    {
        _frame++;
        switch (_frame)
        {
            case 2:
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.W, Keycode = Key.W, Pressed = true });
                break;

            case 4:
                Check("W pressed -> forward axis positive", _keyboard.GetMoveAxis().Y > 0.5f);
                Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.W, Keycode = Key.W, Pressed = false });
                break;

            case 8:
                Check("W released -> axis is zero", _keyboard.GetMoveAxis() == Vector2.Zero);
                // Even with no further events for several frames, the axis stays zero.
                break;

            case 30:
                Check("still zero after 20 idle frames", _keyboard.GetMoveAxis() == Vector2.Zero);
                GD.Print(_failures == 0 ? "[movementtest] OK" : $"[movementtest] FAILED ({_failures})");
                GetTree().Quit(_failures == 0 ? 0 : 1);
                break;
        }
        _ = _pressedWalked;
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[movementtest] PASS {what}" : $"[movementtest] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
