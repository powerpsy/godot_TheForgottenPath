using System.Collections.Generic;
using Godot;

namespace ArannaLike;

/// <summary>
/// Pronounced melee sweep trail: a dynamic ribbon mesh built each frame from the
/// weapon's real motion. Two points of the blade (base near the hand and tip) are sampled
/// over time; the ribbon links the tip path across the last few frames, widening towards
/// the tip and fading towards the tail. Driven only while an attack is playing, so the
/// arc appears during a swing and disappears after it. Built-in Godot 4.8 ribbon
/// (ArrayMesh + unshaded additive material), no external asset.
/// </summary>
public sealed partial class WeaponTrail : MeshInstance3D
{
    private const int MaxPoints = 18;
    private const float TrailDuration = 0.22f;

    private readonly List<Vector3> _tipPoints = new();
    private readonly List<Vector3> _basePoints = new();
    private readonly List<float> _times = new();
    private ArrayMesh _mesh = new();
    private float _now;
    private bool _active;
    private Vector3 _lastTip;

    /// <summary>Ribbon width multiplier (weapon-class dependent).</summary>
    public float WidthMultiplier { get; set; } = 1f;

    /// <summary>Weapon node whose motion the trail follows (set by the hero).</summary>
    public Node3D? Weapon { get; set; }

    /// <summary>Transform of the weapon-local tip (relative to this node's frame) is fixed:
    /// the trail node itself is parented to the weapon and its local axis points at the tip.</summary>
    public Vector3 TipLocal { get; set; } = new Vector3(0f, 1f, 0f);

    public static WeaponTrail Create(Color color)
    {
        var trail = new WeaponTrail { Name = "WeaponTrail", TopLevel = true };
        trail.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = color.Lightened(0.12f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            EmissionEnabled = true,
            Emission = color.Lightened(0.12f),
            EmissionEnergyMultiplier = 4f,
            AlbedoTexture = null,
        };
        trail.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        trail.Visible = false;
        trail._mesh = new ArrayMesh();
        trail.Mesh = trail._mesh;
        // Trail space is world space: keep this node untransformed.
        return trail;
    }

    public void SetActive(bool active)
    {
        if (active == _active)
        {
            return;
        }
        _active = active;
        if (!active)
        {
            _tipPoints.Clear();
            _basePoints.Clear();
            _times.Clear();
            Visible = false;
            _mesh.ClearSurfaces();
            return;
        }
        _tipPoints.Clear();
        _basePoints.Clear();
        _times.Clear();
        _now = 0f;
    }

    /// <summary>Always-on flame mode: enabled as soon as the weapon is attached.</summary>
    public void SetAlwaysOn(bool on)
    {
        SetActive(on);
    }

    public override void _Process(double delta)
    {
        if (!_active)
        {
            return;
        }
        _now += (float)delta;
        // The node is a top-level node (world space) so its transform is the identity after
        // registration; we sample the tip/base from the parent weapon's global transform.
        // The weapon may be freed before the trail (weapon swap, hero death, shutdown).
        if (Weapon == null || !IsInstanceValid(Weapon))
        {
            return;
        }
        Node3D weapon = Weapon;
        Transform3D wt = weapon.GlobalTransform;
        Vector3 tip = wt * TipLocal;
        // Base point: the hand / grip end of the weapon (zero offset): the ribbon starts
        // exactly where the weapon is held and reaches to the tip, like a flame along it.
        Vector3 basePoint = wt * Vector3.Zero;
        // Flame flicker: when the weapon is nearly still (idle pose) give the ribbon a
        // small sinusoidal wobble so it reads as a living flame; damp it while moving fast
        // so real swings are not distorted.
        Vector3 motion = tip - _lastTip;
        float speed = motion.Length() / Mathf.Max(1e-4f, (float)delta);
        _lastTip = tip;
        float wobble = Mathf.Clamp(1f - speed / 2.5f, 0f, 1f);
        if (wobble > 0.01f)
        {
            float w1 = Mathf.Sin(_now * 9f) * 0.06f * wobble;
            float w2 = Mathf.Sin(_now * 7.3f + 1.7f) * 0.09f * wobble;
            tip += wt.Basis * new Vector3(w1, 0f, w2);
            basePoint += wt.Basis * new Vector3(w1 * 0.3f, 0f, w2 * 0.3f);
        }
        _tipPoints.Add(tip);
        _basePoints.Add(basePoint);
        _times.Add(_now);
        while (_times.Count > 0 && _now - _times[0] > TrailDuration)
        {
            _tipPoints.RemoveAt(0);
            _basePoints.RemoveAt(0);
            _times.RemoveAt(0);
        }
        if (_times.Count > MaxPoints)
        {
            _tipPoints.RemoveAt(0);
            _basePoints.RemoveAt(0);
            _times.RemoveAt(0);
        }
        Rebuild();
    }

    private void Rebuild()
    {
        int count = _tipPoints.Count;
        if (count < 2)
        {
            return;
        }
        var vertices = new Vector3[count * 2];
        var colors = new Color[count * 2];
        var indices = new int[(count - 1) * 6];
        Color baseColor = MaterialOverride is StandardMaterial3D m ? m.AlbedoColor : Colors.White;
        for (int i = 0; i < count; i++)
        {
            float age = Mathf.Clamp((_now - _times[i]) / TrailDuration, 0f, 1f);
            // Fade out the tail, bright at the newest end.
            float alpha = (1f - age) * (1f - age);
            Color c = baseColor with { A = alpha };
            Vector3 tip = _tipPoints[i];
            Vector3 basePoint = _basePoints[i];
            vertices[i * 2] = basePoint;
            vertices[i * 2 + 1] = tip;
            colors[i * 2] = c with { A = alpha * 0.15f };
            colors[i * 2 + 1] = c;
            if (i > 0)
            {
                int idx = (i - 1) * 6;
                int a = (i - 1) * 2;
                int b = i * 2;
                indices[idx] = a;
                indices[idx + 1] = a + 1;
                indices[idx + 2] = b;
                indices[idx + 3] = b;
                indices[idx + 4] = a + 1;
                indices[idx + 5] = b + 1;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        _mesh.ClearSurfaces();
        _mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        Visible = true;
    }
}
