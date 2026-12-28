using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Scene entry point. Responsibilities kept deliberately narrow:
/// load content, build the session, wire camera/HUD/input, handle restart.
/// </summary>
public sealed partial class Main : Node3D
{
    private KeyboardInput _input = null!;
    private GameSession? _session;
    private CameraRig? _cameraRig;
    private Hud? _hud;
    private InventoryScreen? _inventory;
    private PartyPanel? _partyPanel;
    private Minimap? _minimap;
    private CampaignContent _content = null!;
    private bool _restartQueued;
    private float _waveDelay;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Inherit;
        Engine.TimeScale = 1.0;
        GameSpeedStore.Speed.Reset();

        _input = new KeyboardInput { Name = "KeyboardInput" };
        AddChild(_input);
        // Background music: random order over assets/audio/music with cross-fades.
        AddChild(new MusicPlayer { Name = "MusicPlayer" });
        // Make sure the window receives keyboard events even if the user clicked away once.
        GetWindow().GrabFocus();

        string path = ProjectSettings.GlobalizePath(GameSession.ContentPath);
        try
        {
            _content = ContentLoader.Load(path);
        }
        catch (Exception exception)
        {
            GD.PushError($"Failed to load content '{path}': {exception.Message}");
            GetTree().Quit(1);
            return;
        }

        StartSession();
    }

    private void StartSession()
    {
        if (_session != null)
        {
            _session.QueueFree();
        }

        // The rig is created first so the session can seed the player's facing from it.
        _cameraRig = new CameraRig { Name = "CameraRig", Keyboard = _input };
        AddChild(_cameraRig);

        _session = GameSession.Create(_content, Random.Shared.NextInt64().ToString(), _cameraRig);
        AddChild(_session);

        _cameraRig.Target = _session;
        _cameraRig.Session = _session;
        _session.AttachCamera(_cameraRig);

        if (_hud != null)
        {
            _hud.QueueFree();
        }
        _hud = Hud.Create(_session);
        AddChild(_hud);

        if (_inventory != null)
        {
            _inventory.QueueFree();
        }
        _inventory = InventoryScreen.Create(_session);
        AddChild(_inventory);

        if (_partyPanel != null)
        {
            _partyPanel.QueueFree();
        }
        _partyPanel = PartyPanel.Create(_session);
        AddChild(_partyPanel);

        if (_minimap != null)
        {
            _minimap.QueueFree();
        }
        _minimap = Minimap.Create(_session);
        AddChild(_minimap);

        _restartQueued = false;
    }

    public override void _Process(double delta)
    {
        if (_session == null || _cameraRig == null)
        {
            return;
        }

        Vector2 axis = _input.GetMoveAxis();
        // The minimap rotates in real time with the camera (camera forward = up).
        if (_minimap != null)
        {
            _minimap.CameraYaw = _cameraRig.CurrentCameraYaw;
        }
        Vector3 direction = _cameraRig.GetForward() * axis.Y + _cameraRig.GetRight() * axis.X;
        if (direction.LengthSquared() > 0.0001f)
        {
            direction = direction.Normalized();
        }
        _session.SetPlayerIntent(_session.Paused ? Vector3.Zero : direction, !_session.Paused && axis.LengthSquared() > 0.0001f);

        // Space: short dash in the current move direction (or facing if standing still).
        if (_input.DashPressed && !_session.Paused)
        {
            _session.TryDash(axis.LengthSquared() > 0.0001f ? direction : Vector3.Zero);
        }

        // Next wave after the arena is cleared, with a short dramatic pause.
        if (_session.WaveCleared && !_session.GameOver)
        {
            _waveDelay += (float)delta;
            if (_waveDelay >= 1.5f)
            {
                _waveDelay = 0f;
                _session.SpawnWave(_session.Wave + 1);
            }
        }
        else
        {
            _waveDelay = 0f;
        }
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.PhysicalKeycode == Key.Tab || key.Keycode == Key.Tab)
            {
                TogglePause();
                GetViewport().SetInputAsHandled();
                return;
            }
            if ((key.PhysicalKeycode == Key.Escape || key.Keycode == Key.Escape) && _session != null && _session.Paused)
            {
                TogglePause();
                GetViewport().SetInputAsHandled();
                return;
            }
            // § (physical key left of 1 on QWERTZ; Key.Section on French layouts, also the
            // position key Quoteleft) cycles the game speed: normal, +25, +50, +75, +100 %.
            Key speedKey = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
            if (speedKey == Key.Section || key.Keycode == Key.Section || speedKey == Key.Quoteleft)
            {
                float factor = GameSpeedStore.Speed.Next();
                // Godot scales every delta with Engine.TimeScale: simulation, animations,
                // projectiles and camera all speed up together (audio stays at normal rate).
                Engine.TimeScale = factor;
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event is InputEventMouseButton mouse && mouse.Pressed)
        {
            // While the overlap screen is open, clicks belong to its buttons.
            if (_inventory != null && _inventory.IsOpen)
            {
                return;
            }
            if (_cameraRig != null)
            {
                if (mouse.ButtonIndex == MouseButton.WheelUp)
                {
                    _cameraRig.Zoom(-1f);
                }
                else if (mouse.ButtonIndex == MouseButton.WheelDown)
                {
                    _cameraRig.Zoom(1f);
                }
                else if (mouse.ButtonIndex == MouseButton.Left && _session != null && _cameraRig.IsInsideTree())
                {
                    int picked = _session.PickEnemyAtScreenPoint(mouse.Position, _cameraRig.Camera);
                    if (picked != 0)
                    {
                        _session.SetPlayerTarget(picked);
                        GetViewport().SetInputAsHandled();
                    }
                }
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.PhysicalKeycode == Key.R || key.Keycode == Key.R)
            {
                Restart();
                return;
            }
            // 1/2/3: convert the whole party to melee / ranged / mage.
            if (_session != null && !_session.Paused)
            {
                Key k = key.PhysicalKeycode != Key.None ? key.PhysicalKeycode : key.Keycode;
                AttackStyle? style = k switch
                {
                    Key.Key1 => AttackStyle.Melee,
                    Key.Key2 => AttackStyle.Ranged,
                    Key.Key3 => AttackStyle.Magic,
                    Key.Key4 => AttackStyle.Nature,
                    _ => null,
                };
                if (style.HasValue)
                {
                    _session.SetPartyStyle(style.Value);
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }
        }
    }

    private void TogglePause()
    {
        if (_session == null || _inventory == null)
        {
            return;
        }
        _session.Paused = !_session.Paused;
        if (_session.Paused)
        {
            _inventory.Open();
        }
        else
        {
            _inventory.Close();
        }
    }

    private void Restart()
    {
        if (_restartQueued)
        {
            return;
        }
        _restartQueued = true;
        StartSession();
    }
}
