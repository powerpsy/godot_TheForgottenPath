using System;
using Godot;

namespace ArannaLike;

/// <summary>
/// Small glowing projectile that flies from the attacker to the victim then bursts.
/// Procedural (no asset dependency): colour and shape vary with the attack style
/// (arrow = thin orange bolt, spell = glowing orb).
/// </summary>
public sealed partial class Projectile : Node3D
{
    private Vector3 _from;
    private Vector3 _to;
    private float _duration;
    private float _elapsed;
    private Action? _onArrived;
    private bool _arrived;

    public static Projectile Spawn(Node parent, Vector3 from, Vector3 to, Color color, bool orb, Action? onArrived = null, float speed = 30f)
    {
        var projectile = new Projectile
        {
            Name = "Projectile",
            Position = from,
            _from = from,
            _to = to,
            _onArrived = onArrived,
        };
        float distance = from.DistanceTo(to);
        projectile._duration = Mathf.Max(0.06f, distance / Mathf.Max(1f, speed));

        var material = new StandardMaterial3D
        {
            AlbedoColor = color,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 2f,
        };
        if (orb)
        {
            projectile.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.18f, Height = 0.36f },
                MaterialOverride = material,
            });
        }
        else
        {
            // Thin bolt along its travel axis.
            projectile.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 0.9f },
                MaterialOverride = material,
                RotationDegrees = new Vector3(90f, 0f, 0f),
            });
        }
        projectile.AddChild(new OmniLight3D { LightColor = color, LightEnergy = 1.5f, OmniRange = 4f });

        parent.AddChild(projectile);
        return projectile;
    }

    public override void _Process(double delta)
    {
        if (_arrived)
        {
            return;
        }
        _elapsed += (float)delta;
        float t = Mathf.Clamp(_elapsed / _duration, 0f, 1f);
        // Slight arc for spells and direct line for arrows.
        Vector3 p = _from.Lerp(_to, t);
        p.Y += Mathf.Sin(t * Mathf.Pi) * 0.25f;
        Position = p;
        Vector3 dir = _to - _from;
        if (dir.LengthSquared() > 0.001f)
        {
            LookAt(p + dir, Vector3.Up);
        }
        if (t >= 1f)
        {
            _arrived = true;
            Position = _to;
            _onArrived?.Invoke();
            QueueFree();
        }
    }
}
