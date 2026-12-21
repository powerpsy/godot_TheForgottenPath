using System;
using Godot;

namespace ArannaLike;

/// <summary>
/// Short-lived impact burst: a few small spheres flying out and fading.
/// Simple, pooled-free and fully procedural (no asset dependency).
/// </summary>
public sealed partial class HitEffect : Node3D
{
    private const int ParticleCount = 6;
    private const float Lifetime = 0.35f;

    private readonly Vector3[] _directions = new Vector3[ParticleCount];
    private readonly MeshInstance3D[] _particles = new MeshInstance3D[ParticleCount];
    private readonly StandardMaterial3D _material = new();
    private float _elapsed;

    public static HitEffect Spawn(Node parent, Vector3 position, Color color, bool big)
    {
        var effect = new HitEffect { Name = "HitEffect", Position = position };
        var rng = new System.Random();
        float scale = big ? 1.5f : 1f;

        effect._material.AlbedoColor = color;
        effect._material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
        effect._material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;

        for (int i = 0; i < ParticleCount; i++)
        {
            var mesh = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.06f * scale, Height = 0.12f * scale },
                MaterialOverride = effect._material,
            };
            effect._particles[i] = mesh;
            effect.AddChild(mesh);

            float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
            float up = (float)(rng.NextDouble() * 0.9 + 0.2);
            var dir = new Vector3(Mathf.Cos(angle), up, Mathf.Sin(angle)).Normalized();
            effect._directions[i] = dir * (float)(1.4 + rng.NextDouble() * 1.2) * scale;
        }

        parent.AddChild(effect);
        return effect;
    }

    public override void _Process(double delta)
    {
        _elapsed += (float)delta;
        float t = Mathf.Clamp(_elapsed / Lifetime, 0f, 1f);
        float p = 1f - (1f - t) * (1f - t);
        for (int i = 0; i < ParticleCount; i++)
        {
            _particles[i].Position = _directions[i] * p;
            _particles[i].Scale = Vector3.One * (1f - t * 0.7f);
        }
        _material.AlbedoColor = new Color(_material.AlbedoColor.R, _material.AlbedoColor.G, _material.AlbedoColor.B, 1f - t);
        if (t >= 1f)
        {
            QueueFree();
        }
    }
}
