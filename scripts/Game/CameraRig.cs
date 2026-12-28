using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Third-person orbiting camera, high-angle party-RPG: high angle, follows the
/// player, Q/E to orbit, mouse wheel to zoom, pitch clamped so the view stays readable.
/// </summary>
public sealed partial class CameraRig : Node3D
{
    private const float MinDistance = 4.5f;
    private const float MaxDistance = 16f;
    private const float MinPitchDeg = 28f;
    private const float MaxPitchDeg = 75f;

    public Node3D? Target { get; set; }
    public KeyboardInput? Keyboard { get; set; }

    /// <summary>Session used to read the player's world position (the ECS is authoritative).</summary>
    public GameSession? Session { get; set; }

    private Camera3D _camera = null!;
    private float _yaw = MathF.PI;
    private float _pitch = 52f * Mathf.Pi / 180f;
    private float _distance = 7.5f;
    private float _currentYaw;
    private float _currentPitch;
    private float _currentDistance;

    /// <summary>Smoothed follow point: trails the player slightly for a soft camera feel.</summary>
    private Vector3 _followPoint;
    private bool _hasFollowPoint;

    /// <summary>Higher = tighter follow, lower = more lag. 6 gives a noticeable but soft trail.</summary>
    public float FollowSharpness { get; set; } = 6f;

    public override void _Ready()
    {
        _camera = new Camera3D
        {
            Name = "Camera",
            Fov = 62f,
            Near = 0.1f,
            Far = 300f,
        };
        AddChild(_camera);
        // The rig is authoritative for the player facing when walking forward.
        _currentYaw = _yaw;
        _currentPitch = _pitch;
        _currentDistance = _distance;
    }

    /// <summary>Camera-relative movement: forward = camera look direction on XZ.</summary>
    public Vector3 GetForward() => new(-MathF.Sin(_yaw), 0f, -MathF.Cos(_yaw));

    /// <summary>World-space camera, used to turn screen clicks into scene picks.</summary>
    public Camera3D Camera => _camera;

    public Vector3 GetRight() => new(MathF.Cos(_yaw), 0f, -MathF.Sin(_yaw));

    public float CameraYaw => _yaw;

    /// <summary>Smoothed camera yaw actually used this frame (for the rotating minimap).</summary>
    public float CurrentCameraYaw => _currentYaw;

    public override void _Process(double delta)
    {
        float dt = (float)delta;

        float rotateInput = 0f;
        // Q/E reversed: Q orbits the camera one way (yaw increases), E the other way.
        if (Keyboard != null && Keyboard.CameraLeft) rotateInput += 1f;
        if (Keyboard != null && Keyboard.CameraRight) rotateInput -= 1f;
        _yaw += rotateInput * 1.8f * dt;

        if (Keyboard != null && Keyboard.ZoomIn)
        {
            _distance -= 6f * dt;
        }
        if (Keyboard != null && Keyboard.ZoomOut)
        {
            _distance += 6f * dt;
        }
        _distance = Mathf.Clamp(_distance, MinDistance, MaxDistance);
        _pitch = Mathf.DegToRad(Mathf.Clamp(Mathf.RadToDeg(_pitch), MinPitchDeg, MaxPitchDeg));

        // Smooth follow.
        float follow = 1f - MathF.Exp(-12f * dt);
        _currentYaw = Mathf.LerpAngle(_currentYaw, _yaw, follow);
        _currentPitch = Mathf.Lerp(_currentPitch, _pitch, follow);
        _currentDistance = Mathf.Lerp(_currentDistance, _distance, follow);

        if (Target != null)
        {
            Vector3 playerPosition = Session != null ? Session.GetPlayerPosition() : Target.GlobalPosition;
            var focus = playerPosition + new Vector3(0f, 1.4f, 0f);
            if (!_hasFollowPoint)
            {
                _followPoint = focus;
                _hasFollowPoint = true;
            }
            else
            {
                // Exponential smoothing: frame-rate independent lag behind the player.
                float lag = 1f - MathF.Exp(-FollowSharpness * dt);
                _followPoint = _followPoint.Lerp(focus, lag);
            }
            GlobalPosition = _followPoint;

            var offset = new Vector3(
                0f,
                MathF.Sin(_currentPitch),
                MathF.Cos(_currentPitch)) * _currentDistance;
            offset = offset.Rotated(Vector3.Up, _currentYaw);
            _camera.GlobalPosition = _followPoint + offset;
            // Look at the smoothed pivot (chest height): the slight lag makes the hero
            // drift ahead of the camera when running, then settle — the "camera trailing" feel.
            _camera.LookAt(_followPoint, Vector3.Up);
        }
    }

    /// <summary>Applies wheel zoom from Main.</summary>
    public void Zoom(float amount) => _distance = Mathf.Clamp(_distance + amount * 1.2f, MinDistance, MaxDistance);
}
