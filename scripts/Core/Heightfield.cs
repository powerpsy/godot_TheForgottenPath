using System;
using System.Collections.Generic;
using System.IO;

namespace ArannaLike.Core;

/// <summary>
/// Terrain height field of a level: one height per grid vertex ((Width+1) x (Height+1)),
/// bilinear interpolation inside a tile. World coordinates: x = (col - W/2) * TileSize,
/// z = (row - H/2) * TileSize, so vertex (c,r) sits at world ((c - W/2)*tile, (r - H/2)*tile).
/// Pure logic (no Godot) so it is testable in Core.Tests.
/// </summary>
public sealed class Heightfield
{
    private readonly float[] _heights;

    public int Width { get; }
    public int Height { get; }
    public float TileSize { get; }

    public Heightfield(int width, int height, float tileSize, float[] heights)
    {
        Width = width;
        Height = height;
        TileSize = tileSize <= 0f ? 1f : tileSize;
        _heights = heights;
    }

    /// <summary>Height at grid vertex (col,row), clamped to the grid.</summary>
    public float Vertex(int col, int row)
    {
        col = Math.Clamp(col, 0, Width);
        row = Math.Clamp(row, 0, Height);
        return _heights[row * (Width + 1) + col];
    }

    /// <summary>Height at a fractional grid coordinate (vertex units: 0..Width, 0..Height).</summary>
    public float HeightAtGrid(float col, float row)
    {
        col = Math.Clamp(col, 0f, Width);
        row = Math.Clamp(row, 0f, Height);
        int c0 = Math.Min((int)MathF.Floor(col), Width - 1);
        int r0 = Math.Min((int)MathF.Floor(row), Height - 1);
        float fx = col - c0;
        float fy = row - r0;
        float h00 = _heights[r0 * (Width + 1) + c0];
        float h10 = _heights[r0 * (Width + 1) + c0 + 1];
        float h01 = _heights[(r0 + 1) * (Width + 1) + c0];
        float h11 = _heights[(r0 + 1) * (Width + 1) + c0 + 1];
        float a = h00 + (h10 - h00) * fx;
        float b = h01 + (h11 - h01) * fx;
        return a + (b - a) * fy;
    }

    /// <summary>Height at a world position (x,z).</summary>
    public float HeightAtWorld(float x, float z)
    {
        float col = x / TileSize + Width * 0.5f;
        float row = z / TileSize + Height * 0.5f;
        return HeightAtGrid(col, row);
    }

    /// <summary>Normal at a world position (for orienting props / markers along the slope).</summary>
    public (float Nx, float Ny, float Nz) NormalAtWorld(float x, float z)
    {
        const float e = 0.05f;
        float hx = HeightAtWorld(x + e, z) - HeightAtWorld(x - e, z);
        float hz = HeightAtWorld(x, z + e) - HeightAtWorld(x, z - e);
        float nx = -hx / (2f * e);
        float nz = -hz / (2f * e);
        float ny = 1f;
        float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
        return (nx / len, ny / len, nz / len);
    }

    public float MinHeight
    {
        get
        {
            float m = float.MaxValue;
            foreach (float h in _heights) m = MathF.Min(m, h);
            return m;
        }
    }

    public float MaxHeight
    {
        get
        {
            float m = float.MinValue;
            foreach (float h in _heights) m = MathF.Max(m, h);
            return m;
        }
    }

    public static Heightfield Flat(int width, int height, float tileSize = 1f)
        => new(width, height, tileSize, new float[(width + 1) * (height + 1)]);
}

/// <summary>
/// Builds a Heightfield from a level's grid: rolling hills and valleys, flattened around
/// paths, bridges, river and the start so the party can walk there without climbing cliffs.
/// </summary>
public static class TerrainGenerator
{
    /// <summary>Maximum height of hills (metres) — hills rise from 0 up to this value.</summary>
    public const float Amplitude = 3.8f;

    /// <summary>Creates the height field of a level, optionally using an explicit heights list
    /// (level.HeightMap, one float per vertex, row-major) when provided.</summary>
    public static Heightfield Build(LevelDefinition level)
    {
        int w = level.Width;
        int h = level.Height;
        int vw = w + 1;
        int vh = h + 1;

        if (level.HeightMap is { Count: > 0 })
        {
            if (level.HeightMap.Count != vw * vh)
            {
                throw new InvalidDataException($"heightMap has {level.HeightMap.Count} entries, expected {vw * vh} ({vw} x {vh} vertices).");
            }
            // Round to millimetre-ish for stable tests and smaller files.
            var explicitHeights = new float[vw * vh];
            for (int i = 0; i < explicitHeights.Length; i++)
            {
                explicitHeights[i] = level.HeightMap[i];
            }
            return new Heightfield(w, h, level.TileSize, explicitHeights);
        }

        var heights = new float[vw * vh];
        // Rolling hills and valleys from deterministic multi-octave value noise. Features
        // span ~24-40 tiles (big hills), with a finer octave for smaller mounds.
        float scale = MathF.Max(0.25f, level.TerrainScale);
        float amplitude = level.TerrainAmplitude > 0f ? level.TerrainAmplitude : Amplitude;
        float feature = 26f * level.TileSize / scale;
        for (int r = 0; r < vh; r++)
        {
            for (int c = 0; c < vw; c++)
            {
                float nx = c * level.TileSize / feature + 3.7f;
                float nz = r * level.TileSize / feature + 8.1f;
                float big = ValueNoise(nx, nz) * 0.62f + ValueNoise(nx * 1.9f + 4.2f, nz * 1.9f + 7.3f) * 0.38f;
                float small = ValueNoise(nx * 4.3f + 1.1f, nz * 4.3f + 2.6f) * 0.25f;
                // Shape: broad hills rise above the base plane, valleys dip below it.
                float n = (big - 0.5f) * 2f + (small - 0.125f);
                heights[r * vw + c] = n * amplitude;
            }
        }

        // Roads, bridges and the river follow a gently averaged terrain so the party can
        // walk them without cliffs; their surface keeps the broader slope of the hills.
        var averaged = new float[vw * vh];
        for (int r = 0; r < vh; r++)
        {
            for (int c = 0; c < vw; c++)
            {
                float sum = 0f;
                int count = 0;
                for (int dr = -4; dr <= 4; dr++)
                {
                    for (int dc = -4; dc <= 4; dc++)
                    {
                        int cc = c + dc;
                        int rr = r + dr;
                        if (cc < 0 || cc >= vw || rr < 0 || rr >= vh) continue;
                        sum += heights[rr * vw + cc];
                        count++;
                    }
                }
                averaged[r * vw + c] = count > 0 ? sum / count : heights[r * vw + c];
            }
        }
        for (int r = 0; r < vh; r++)
        {
            for (int c = 0; c < vw; c++)
            {
                int tileC = Math.Clamp(c, 0, w - 1);
                int tileR = Math.Clamp(r, 0, h - 1);
                char t = level.Tile(tileC, tileR);
                float weight = 0f;
                switch (t)
                {
                    case 'P':
                    case 'S':
                        weight = 0.85f;
                        break;
                    case '=':
                        weight = 0.95f;
                        break;
                    case '~':
                        weight = 0.6f;
                        break;
                    default:
                        weight = 0f;
                        break;
                }
                if (weight > 0f)
                {
                    heights[r * vw + c] = heights[r * vw + c] * (1f - weight) + averaged[r * vw + c] * weight;
                }
            }
        }

        // Small smoothing pass (soft hills, no faceted peaks).
        var blurred = new float[vw * vh];
        for (int r = 0; r < vh; r++)
        {
            for (int c = 0; c < vw; c++)
            {
                float sum = 0f;
                float wsum = 0f;
                for (int dr = -2; dr <= 2; dr++)
                {
                    for (int dc = -2; dc <= 2; dc++)
                    {
                        int cc = c + dc;
                        int rr = r + dr;
                        if (cc < 0 || cc >= vw || rr < 0 || rr >= vh) continue;
                        float k = 1f - (MathF.Abs(dc) + MathF.Abs(dr)) / 5f;
                        if (k <= 0f) continue;
                        sum += heights[rr * vw + cc] * k;
                        wsum += k;
                    }
                }
                blurred[r * vw + c] = wsum > 0f ? sum / wsum * 0.5f + heights[r * vw + c] * 0.5f : heights[r * vw + c];
            }
        }

        // The starting area is levelled to a gentle plateau so everyone spawns on solid ground.
        float baseH = blurred[(h / 2) * vw + w / 2];
        for (int r = 0; r < vh; r++)
        {
            for (int c = 0; c < vw; c++)
            {
                if (level.Start != null)
                {
                    float dx = c - (level.Start.Col + 0.5f);
                    float dz = r - (level.Start.Row + 0.5f);
                    float d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d < 6f)
                    {
                        float k = 1f - d / 6f;
                        k = k * k * (3f - 2f * k);
                        blurred[r * vw + c] = blurred[r * vw + c] * (1f - k * 0.5f) + baseH * (k * 0.5f);
                    }
                }
            }
        }

        return new Heightfield(w, h, level.TileSize, blurred);
    }

    /// <summary>2D value noise in [0,1] on an integer lattice with smoothstep, summed octaves.</summary>
    private static float Noise(float x, float y, int octaves)
    {
        float total = 0f;
        float amp = 1f;
        float freq = 1f;
        float norm = 0f;
        for (int o = 0; o < octaves; o++)
        {
            total += ValueNoise(x * freq, y * freq) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2.07f;
        }
        return total / norm;
    }

    private static float ValueNoise(float x, float y)
    {
        int xi = (int)MathF.Floor(x);
        int yi = (int)MathF.Floor(y);
        float xf = x - xi;
        float yf = y - yi;
        float u = xf * xf * (3f - 2f * xf);
        float v = yf * yf * (3f - 2f * yf);
        float a = Hash(xi, yi);
        float b = Hash(xi + 1, yi);
        float c = Hash(xi, yi + 1);
        float d = Hash(xi + 1, yi + 1);
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }

    private static float Hash(int x, int y)
    {
        unchecked
        {
            uint n = (uint)(x * 374761393 + y * 668265263 + 1442695041);
            n = (n ^ (n >> 13)) * 1274126177u;
            n ^= n >> 16;
            return (n & 0xFFFFFF) / 16777215f;
        }
    }
}
