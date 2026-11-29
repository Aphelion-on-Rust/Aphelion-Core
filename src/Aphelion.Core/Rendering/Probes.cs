using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>
/// A cloud of light probes. Each probe stores L2 spherical harmonics (raw radiance SH, not convolved).
/// Populate by hand or with <see cref="Aphelion.Lighting.LightBaker.BakeProbes"/>.
/// Interpolation in v0.0.1 is inverse-distance weighting over the nearest probes (tetrahedral interpolation is planned).
/// </summary>
public sealed class LightProbeGroup : Component
{
    /// <summary>Probe positions in the entity's local space.</summary>
    public List<Vector3> Positions { get; } = new();
    /// <summary>Baked coefficients, same length as <see cref="Positions"/> once baked.</summary>
    public List<SphericalHarmonics9> Baked { get; } = new();
    public int Neighbors { get; set; } = 4;

    public bool HasBakedData => Baked.Count > 0 && Baked.Count == Positions.Count;

    public Vector3 WorldPosition(int i) => Vector3.Transform(Positions[i], Transform.WorldMatrix);

    /// <summary>Convenience: fill a regular grid of probes (local space).</summary>
    public void FillGrid(Vector3 min, Vector3 max, int nx, int ny, int nz)
    {
        Positions.Clear(); Baked.Clear();
        for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    var t = new Vector3(nx > 1 ? x / (float)(nx - 1) : 0.5f, ny > 1 ? y / (float)(ny - 1) : 0.5f, nz > 1 ? z / (float)(nz - 1) : 0.5f);
                    Positions.Add(Vector3.Lerp(min, max, t));
                }
    }

    /// <summary>Raw (non-convolved) SH at a world position, or null if there is no baked data.</summary>
    public SphericalHarmonics9? Sample(Vector3 worldPos)
    {
        if (!HasBakedData) return null;
        int k = Math.Min(Math.Max(1, Neighbors), Positions.Count);
        Span<int> best = stackalloc int[8];
        Span<float> bestD = stackalloc float[8];
        k = Math.Min(k, 8);
        int found = 0;
        for (int i = 0; i < Positions.Count; i++)
        {
            float d = Vector3.DistanceSquared(WorldPosition(i), worldPos);
            if (found < k) { best[found] = i; bestD[found] = d; found++; }
            else
            {
                int worst = 0;
                for (int j = 1; j < k; j++) if (bestD[j] > bestD[worst]) worst = j;
                if (d < bestD[worst]) { best[worst] = i; bestD[worst] = d; }
            }
        }
        var acc = new SphericalHarmonics9();
        float wsum = 0f;
        for (int j = 0; j < found; j++)
        {
            float w = 1f / (MathF.Sqrt(bestD[j]) + 1e-3f);
            w *= w;
            acc = acc + Baked[best[j]] * w;
            wsum += w;
        }
        return wsum > 0 ? acc * (1f / wsum) : null;
    }
}

public enum ReflectionProbeMode { Baked, Realtime, Custom }

/// <summary>CPU cubemap, 6 faces in GL order: +X, -X, +Y, -Y, +Z, -Z.</summary>
public sealed class CubemapData
{
    public int Size { get; }
    public Color[][] Faces { get; }

    public CubemapData(int size)
    {
        Size = size;
        Faces = new Color[6][];
        for (int f = 0; f < 6; f++) Faces[f] = new Color[size * size];
    }

    /// <summary>Direction through texel center (px,py) of a face (GL cubemap convention).</summary>
    public Vector3 TexelDirection(int face, int px, int py)
    {
        float u = (px + 0.5f) / Size * 2f - 1f, v = (py + 0.5f) / Size * 2f - 1f;
        Vector3 d = face switch
        {
            0 => new Vector3(1, -v, -u),
            1 => new Vector3(-1, -v, u),
            2 => new Vector3(u, 1, v),
            3 => new Vector3(u, -1, -v),
            4 => new Vector3(u, -v, 1),
            _ => new Vector3(-u, -v, -1),
        };
        return Vector3.Normalize(d);
    }

    public Color Sample(Vector3 dir)
    {
        float ax = MathF.Abs(dir.X), ay = MathF.Abs(dir.Y), az = MathF.Abs(dir.Z);
        int face; float sc, tc, ma;
        if (ax >= ay && ax >= az) { ma = ax; if (dir.X > 0) { face = 0; sc = -dir.Z; tc = -dir.Y; } else { face = 1; sc = dir.Z; tc = -dir.Y; } }
        else if (ay >= az) { ma = ay; if (dir.Y > 0) { face = 2; sc = dir.X; tc = dir.Z; } else { face = 3; sc = dir.X; tc = -dir.Z; } }
        else { ma = az; if (dir.Z > 0) { face = 4; sc = dir.X; tc = -dir.Y; } else { face = 5; sc = -dir.X; tc = -dir.Y; } }
        float s = (sc / ma + 1f) * 0.5f, t = (tc / ma + 1f) * 0.5f;
        int px = Math.Clamp((int)(s * Size), 0, Size - 1), py = Math.Clamp((int)(t * Size), 0, Size - 1);
        return Faces[face][py * Size + px];
    }
}

/// <summary>Captures the surrounding environment for reflections. Bake with <c>LightBaker.BakeReflectionProbe</c>.</summary>
public sealed class ReflectionProbe : Component
{
    public ReflectionProbeMode Mode { get; set; } = ReflectionProbeMode.Baked;
    public int Resolution { get; set; } = 32;
    public Vector3 Center { get; set; } = Vector3.Zero;
    public Vector3 BoxSize { get; set; } = new(10, 10, 10);
    public bool BoxProjection { get; set; } = true;
    public float Intensity { get; set; } = 1f;
    public int Importance { get; set; } = 1;
    public CubemapData? Cubemap { get; set; }

    public Vector3 ProbeCenter => Transform.WorldPosition + Center;

    public bool Contains(Vector3 worldPos)
    {
        var d = worldPos - ProbeCenter; var h = BoxSize * 0.5f;
        return MathF.Abs(d.X) <= h.X && MathF.Abs(d.Y) <= h.Y && MathF.Abs(d.Z) <= h.Z;
    }

    /// <summary>Parallax-correct a reflection direction for a shaded point (box projection).</summary>
    public Vector3 BoxProjectDirection(Vector3 worldPos, Vector3 dir)
    {
        if (!BoxProjection) return dir;
        var c = ProbeCenter; var h = BoxSize * 0.5f;
        float tMin = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            float d = MathUtil.Axis(dir, i), p = MathUtil.Axis(worldPos, i);
            if (MathF.Abs(d) < 1e-6f) continue;
            float bound = MathUtil.Axis(c, i) + (d > 0 ? MathUtil.Axis(h, i) : -MathUtil.Axis(h, i));
            tMin = MathF.Min(tMin, (bound - p) / d);
        }
        if (float.IsInfinity(tMin) || tMin < 0) return dir;
        return MathUtil.SafeNormalize(worldPos + dir * tMin - c, dir);
    }

    public Color Sample(Vector3 worldPos, Vector3 reflectDir)
    {
        if (Cubemap == null) return Color.Black;
        return Cubemap.Sample(BoxProjectDirection(worldPos, reflectDir)) * Intensity;
    }
}
