using Godot;
using ArannaLike.Core;

namespace ArannaLike;

/// <summary>
/// Minimap: translucent panel pinned to the bottom-right corner, fed by the campaign level
/// grid; draws the party (blue) and living enemies (red) as dots.
/// </summary>
public partial class MinimapTest : Node
{
    private int _failures;
    private Minimap _minimap = null!;
    private Minimap.MinimapView _view = null!;
    private int _frame;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        var session = GameSession.Create(content, "minimap", null);
        AddChild(session);
        session.SetProcess(false);
        _minimap = Minimap.Create(session);
        AddChild(_minimap);
    }

    public override void _Process(double delta)
    {
        _frame++;
        if (_frame == 3)
        {
            _view = _minimap.FindChild("View", true, false) as Minimap.MinimapView;
            Check("minimap view exists", _view != null);
            Vector2 viewport = GetViewport().GetVisibleRect().Size;
            Check($"minimap is bottom-right (pos {_view?.Position}, viewport {viewport})",
                _view != null
                && _view.Position.X > viewport.X * 0.5f
                && _view.Position.Y > viewport.Y * 0.5f
                && Mathf.Abs(_view.Position.X + _view.Size.X + 8f - viewport.X) < 1f
                && Mathf.Abs(_view.Position.Y + _view.Size.Y + 8f - viewport.Y) < 1f);
            Check("minimap is translucent", Minimap.PanelAlpha < 1f && Minimap.MapAlpha < 1f && Minimap.PanelAlpha > 0.2f);
            Check("minimap sits below the party panel layer", _minimap?.Layer < 5);
            // Real-time rotation: the camera yaw drives the view rotation.
            _minimap!.CameraYaw = 1.2f;
            Check("camera yaw is forwarded to the minimap view", _view != null && Mathf.Abs(_view.CameraYaw - 1.2f) < 0.0001f);
            _minimap!.CameraYaw = 0f;
        }
        if (_frame == 5)
        {
            // Draw on the view directly to make sure _Draw runs with the level texture.
            _view?.QueueRedraw();
        }
        if (_frame == 8)
        {
            GD.Print(_failures == 0 ? "[minimap] OK" : $"[minimap] FAILED ({_failures})");
            GetTree().Quit(_failures == 0 ? 0 : 1);
        }
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[minimap] PASS {what}" : $"[minimap] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
