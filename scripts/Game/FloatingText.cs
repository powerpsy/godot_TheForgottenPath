using Godot;

namespace ArannaLike;

/// <summary>Floating combat text: spawns at a world position and rises while fading out.</summary>
public sealed partial class FloatingText : Node3D
{
    private Label3D _label = null!;
    private float _elapsed;
    private float _lifetime = 0.9f;
    private Vector3 _basePosition;

    public static FloatingText Spawn(Node parent, Vector3 position, string text, Color color, float scale = 1f)
    {
        var floating = new FloatingText { Name = "FloatingText" };
        floating._basePosition = position;
        floating.Position = position;

        var label = new Label3D
        {
            Text = text,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 64,
            PixelSize = 0.006f * scale,
            Modulate = color,
            OutlineSize = 12,
            OutlineModulate = new Color(0f, 0f, 0f, 0.9f),
        };
        floating._label = label;
        floating.AddChild(label);
        parent.AddChild(floating);
        return floating;
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        float t = Mathf.Clamp(_elapsed / _lifetime, 0f, 1f);
        // Rise and fade, with an ease-out arc so the first moment is readable.
        float rise = 1f - (1f - t) * (1f - t);
        Position = _basePosition + new Vector3(0f, 1.1f * rise, 0f);
        float alpha = 1f - t * t;
        _label.Modulate = new Color(_label.Modulate.R, _label.Modulate.G, _label.Modulate.B, alpha);
        _label.OutlineModulate = new Color(0f, 0f, 0f, alpha * 0.9f);
        if (t >= 1f)
        {
            QueueFree();
        }
    }
}
