using System;
using ArannaLike.Core;
using Godot;

namespace ArannaLike;

/// <summary>
/// Regression test: a dash across a hill must keep the player on the ground surface.
/// Before the fix the body was moved horizontally at its previous altitude (the physics
/// body has no vertical velocity and does not snap), so the hero hovered above the hill
/// and kept that altitude while moving. Now the height field is authoritative for the
/// player's Y on every frame, including during the dash.
/// </summary>
public partial class TerrainDashTest : Node
{
    private int _failures;
    private int _frame;
    private GameSession _session = null!;
    private float _startGround;
    private Vector3 _startPos;

    public override void _Ready()
    {
        var content = ContentLoader.Load(ProjectSettings.GlobalizePath(GameSession.ContentPath));
        _session = GameSession.Create(content, "terrain-dash", null);
        AddChild(_session);
        _session.SetProcess(false);
    }

    public override void _Process(double delta)
    {
        _frame++;
        if (_frame != 2)
        {
            return;
        }

        LevelDefinition level = _session.Level!;
        Heightfield field = TerrainCache.Get(level);
        // Find a steep hill (gradient magnitude) where a dash would cross the slope.
        float bestSlope = 0f;
        float bx = 0f, bz = 0f;
        for (int row = 6; row < level.Height - 6; row += 3)
        {
            for (int col = 6; col < level.Width - 6; col += 3)
            {
                var (x, z) = level.GridToWorld(col, row);
                float h0 = field.HeightAtWorld(x, z);
                float gx = field.HeightAtWorld(x + 1f, z) - h0;
                float gz = field.HeightAtWorld(x, z + 1f) - h0;
                float slope = MathF.Sqrt(gx * gx + gz * gz);
                if (slope > bestSlope)
                {
                    bestSlope = slope;
                    bx = x;
                    bz = z;
                }
            }
        }
        Check($"steep hill found (slope {bestSlope:0.00})", bestSlope > 0.05f);

        // Teleport the player onto the hill, then dash in the downhill direction.
        float ground = field.HeightAtWorld(bx, bz);
        ref var pos = ref _session.World.Get<Position>(_session.PlayerEntityId);
        pos = new Position(bx, ground, bz);
        var (nx, _, nz) = field.NormalAtWorld(bx, bz);
        Vector3 downhill = new Vector3(-nx, 0f, -nz);
        downhill = downhill.LengthSquared() > 0.0001f ? downhill.Normalized() : new Vector3(1f, 0f, 0f);
        _session.SetPlayerIntent(downhill, true);
        _session.Advance(1f / 60f);
        _startGround = field.HeightAtWorld(pos.X, pos.Z);
        _startPos = _session.GetPlayerPosition();

        // Trigger the dash and run a second of game time covering boost + landing.
        bool dash = _session.TryDash(downhill);
        Check("dash starts on the hill", dash);
        float maxError = 0f;
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < 60; i++)
        {
            _session.Advance(1f / 60f);
            Vector3 p = _session.GetPlayerPosition();
            float g = field.HeightAtWorld(p.X, p.Z);
            float err = MathF.Abs(p.Y - g);
            maxError = MathF.Max(maxError, err);
            minY = MathF.Min(minY, p.Y);
            maxY = MathF.Max(maxY, p.Y);
        }
        Vector3 end = _session.GetPlayerPosition();
        float travel = new Vector2(end.X - _startPos.X, end.Z - _startPos.Z).Length();
        float groundDelta = field.HeightAtWorld(end.X, end.Z) - _startGround;
        Check($"dash covered ground (moved {travel:0.00} m)", travel > 1.5f);
        Check($"height followed the slope (start {_startGround:0.00} m -> end {end.Y:0.00} m)", MathF.Abs(groundDelta) > 0.05f);
        Check($"player stays on the terrain every dash frame (max error {maxError:0.000} m)", maxError < 0.02f);
        Check("player never starts hovering above the hill", maxY - minY > 0.01f || MathF.Abs(groundDelta) < 0.01f);

        GD.Print(_failures == 0 ? "[terraindash] OK" : $"[terraindash] FAILED ({_failures})");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string what, bool ok)
    {
        GD.Print(ok ? $"[terraindash] PASS {what}" : $"[terraindash] FAIL {what}");
        if (!ok)
        {
            _failures++;
        }
    }
}
