using Godot;

namespace ArannaLike;

/// <summary>
/// Keyboard state for gameplay. The engine's live key state (polled every frame) is the
/// only source of truth for "is it held": a missed/lost release event can therefore never
/// leave the player walking forever. InputEventKey is used only as a short-lived fallback
/// when the live poll reports nothing right after a press (some remote-desktop / injected
/// input paths), and that fallback expires by itself after a couple of frames without key
/// activity. Uses physical keycodes first (layout-independent: WASD on AZERTY/QWERTZ/Dvorak),
/// then logical keycodes. Note: on some drivers only the logical code is reported as pressed,
/// which is why both are polled.
/// </summary>
public sealed partial class KeyboardInput : Node
{
    public bool Forward { get; private set; }
    public bool Back { get; private set; }
    public bool Left { get; private set; }
    public bool Right { get; private set; }
    public bool CameraLeft { get; private set; }
    public bool CameraRight { get; private set; }
    public bool ZoomIn { get; private set; }
    public bool ZoomOut { get; private set; }

    /// <summary>True for the single frame after a dash key (Space) press; reset each poll.</summary>
    public bool DashPressed { get; private set; }

    private static readonly Key[] ForwardKeys = { Key.W, Key.Up };
    private static readonly Key[] BackKeys = { Key.S, Key.Down };
    private static readonly Key[] LeftKeys = { Key.A, Key.Left };
    private static readonly Key[] RightKeys = { Key.D, Key.Right };
    private static readonly Key[] CameraLeftKeys = { Key.Q };
    private static readonly Key[] CameraRightKeys = { Key.E };
    private static readonly Key[] ZoomInKeys = { Key.Equal };
    private static readonly Key[] ZoomOutKeys = { Key.Minus };
    private static readonly Key[] DashKeys = { Key.Space };

    /// <summary>Frames a press-only fallback survives while the live poll still reports nothing.</summary>
    private const int FallbackFrames = 2;

    private int _fallbackForward, _fallbackBack, _fallbackLeft, _fallbackRight;
    private int _fallbackCameraLeft, _fallbackCameraRight, _fallbackZoomIn, _fallbackZoomOut;
    private bool _pendingDash;
    private bool _dashHeld;

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventKey key)
        {
            return;
        }
        if (!key.Pressed)
        {
            // A release event never creates or extends state; it only clears fallbacks.
            if (Matches(ForwardKeys, key.PhysicalKeycode, key.Keycode)) _fallbackForward = 0;
            if (Matches(BackKeys, key.PhysicalKeycode, key.Keycode)) _fallbackBack = 0;
            if (Matches(LeftKeys, key.PhysicalKeycode, key.Keycode)) _fallbackLeft = 0;
            if (Matches(RightKeys, key.PhysicalKeycode, key.Keycode)) _fallbackRight = 0;
            if (Matches(CameraLeftKeys, key.PhysicalKeycode, key.Keycode)) _fallbackCameraLeft = 0;
            if (Matches(CameraRightKeys, key.PhysicalKeycode, key.Keycode)) _fallbackCameraRight = 0;
            if (Matches(ZoomInKeys, key.PhysicalKeycode, key.Keycode)) _fallbackZoomIn = 0;
            if (Matches(ZoomOutKeys, key.PhysicalKeycode, key.Keycode)) _fallbackZoomOut = 0;
            return;
        }
        // Press: arm a short fallback for the rare path where the poll cannot see the key.
        if (Matches(ForwardKeys, key.PhysicalKeycode, key.Keycode)) _fallbackForward = FallbackFrames;
        if (Matches(BackKeys, key.PhysicalKeycode, key.Keycode)) _fallbackBack = FallbackFrames;
        if (Matches(LeftKeys, key.PhysicalKeycode, key.Keycode)) _fallbackLeft = FallbackFrames;
        if (Matches(RightKeys, key.PhysicalKeycode, key.Keycode)) _fallbackRight = FallbackFrames;
        if (Matches(CameraLeftKeys, key.PhysicalKeycode, key.Keycode)) _fallbackCameraLeft = FallbackFrames;
        if (Matches(CameraRightKeys, key.PhysicalKeycode, key.Keycode)) _fallbackCameraRight = FallbackFrames;
        if (Matches(ZoomInKeys, key.PhysicalKeycode, key.Keycode)) _fallbackZoomIn = FallbackFrames;
        if (Matches(ZoomOutKeys, key.PhysicalKeycode, key.Keycode)) _fallbackZoomOut = FallbackFrames;
        if (Matches(DashKeys, key.PhysicalKeycode, key.Keycode) && !key.Echo) _pendingDash = true;
    }

    public override void _Process(double delta)
    {
        bool pollForward = Poll(ForwardKeys);
        bool pollBack = Poll(BackKeys);
        bool pollLeft = Poll(LeftKeys);
        bool pollRight = Poll(RightKeys);
        bool pollCameraLeft = Poll(CameraLeftKeys);
        bool pollCameraRight = Poll(CameraRightKeys);
        bool pollZoomIn = Poll(ZoomInKeys);
        bool pollZoomOut = Poll(ZoomOutKeys);

        // The live poll wins. A fallback only survives if the poll is blind to a press.
        Forward = pollForward || _fallbackForward > 0;
        Back = pollBack || _fallbackBack > 0;
        Left = pollLeft || _fallbackLeft > 0;
        Right = pollRight || _fallbackRight > 0;
        CameraLeft = pollCameraLeft || _fallbackCameraLeft > 0;
        CameraRight = pollCameraRight || _fallbackCameraRight > 0;
        ZoomIn = pollZoomIn || _fallbackZoomIn > 0;
        ZoomOut = pollZoomOut || _fallbackZoomOut > 0;
        // Edge detection: one dash per press, never a repeat while the key stays held.
        bool dashHeld = Poll(DashKeys);
        DashPressed = _pendingDash || (dashHeld && !_dashHeld);
        _dashHeld = dashHeld;
        _pendingDash = false;

        // Any fallback not backed by the poll right now expires.
        if (!pollForward) _fallbackForward = _fallbackForward > 0 ? _fallbackForward - 1 : 0;
        if (!pollBack) _fallbackBack = _fallbackBack > 0 ? _fallbackBack - 1 : 0;
        if (!pollLeft) _fallbackLeft = _fallbackLeft > 0 ? _fallbackLeft - 1 : 0;
        if (!pollRight) _fallbackRight = _fallbackRight > 0 ? _fallbackRight - 1 : 0;
        if (!pollCameraLeft) _fallbackCameraLeft = _fallbackCameraLeft > 0 ? _fallbackCameraLeft - 1 : 0;
        if (!pollCameraRight) _fallbackCameraRight = _fallbackCameraRight > 0 ? _fallbackCameraRight - 1 : 0;
        if (!pollZoomIn) _fallbackZoomIn = _fallbackZoomIn > 0 ? _fallbackZoomIn - 1 : 0;
        if (!pollZoomOut) _fallbackZoomOut = _fallbackZoomOut > 0 ? _fallbackZoomOut - 1 : 0;
    }

    public override void _Notification(int what)
    {
        // Releasing all keys when the window loses focus avoids stuck movement keys.
        if (what == NotificationWMWindowFocusOut || what == NotificationApplicationFocusOut)
        {
            ReleaseAll();
        }
    }

    public void ReleaseAll()
    {
        Forward = Back = Left = Right = false;
        CameraLeft = CameraRight = false;
        ZoomIn = ZoomOut = false;
        DashPressed = false;
        _pendingDash = false;
        _dashHeld = false;
        _fallbackForward = _fallbackBack = _fallbackLeft = _fallbackRight = 0;
        _fallbackCameraLeft = _fallbackCameraRight = _fallbackZoomIn = _fallbackZoomOut = 0;
    }

    private static bool Poll(Key[] keys)
    {
        foreach (var key in keys)
        {
            if (Input.IsPhysicalKeyPressed(key) || Input.IsKeyPressed(key))
            {
                return true;
            }
        }
        return false;
    }

    private static bool Matches(Key[] keys, Key physical, Key logical)
    {
        foreach (var key in keys)
        {
            if (key == physical || key == logical)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Movement axis in screen-independent space: X = strafe, Y = forward.</summary>
    public Vector2 GetMoveAxis()
    {
        var axis = Vector2.Zero;
        if (Forward) axis.Y += 1f;
        if (Back) axis.Y -= 1f;
        if (Right) axis.X += 1f;
        if (Left) axis.X -= 1f;
        return axis.LengthSquared() > 1f ? axis.Normalized() : axis;
    }

    public float GetCameraRotation() => (CameraRight ? 1f : 0f) - (CameraLeft ? 1f : 0f);

    public float GetZoom() => (ZoomOut ? 1f : 0f) - (ZoomIn ? 1f : 0f);
}
