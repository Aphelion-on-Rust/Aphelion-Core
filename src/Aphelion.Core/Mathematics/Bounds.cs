using System;
using System.Numerics;

namespace Aphelion.Mathematics;

public readonly struct Ray3
{
    public readonly Vector3 Origin;
    public readonly Vector3 Direction; // normalized

    public Ray3(Vector3 origin, Vector3 direction)
    {
        Origin = origin;
        Direction = MathUtil.SafeNormalize(direction, Vector3.UnitZ);
    }
    public Vector3 GetPoint(float t) => Origin + Direction * t;
}

/// <summary>Axis-aligned bounding box (3D).</summary>
public struct Bounds3
{
    public Vector3 Min, Max;

    public Bounds3(Vector3 min, Vector3 max) { Min = min; Max = max; }
    public static Bounds3 FromCenterExtents(Vector3 c, Vector3 e) => new(c - e, c + e);
    public static Bounds3 Empty => new(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));

    public readonly Vector3 Center => (Min + Max) * 0.5f;
    public readonly Vector3 Size => Max - Min;
    public readonly Vector3 Extents => Size * 0.5f;
    public readonly bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z;

    public void Encapsulate(Vector3 p) { Min = Vector3.Min(Min, p); Max = Vector3.Max(Max, p); }
    public void Encapsulate(in Bounds3 b) { Min = Vector3.Min(Min, b.Min); Max = Vector3.Max(Max, b.Max); }
    public readonly Bounds3 Expanded(float amount) => new(Min - new Vector3(amount), Max + new Vector3(amount));

    public readonly bool Contains(Vector3 p) =>
        p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y && p.Z >= Min.Z && p.Z <= Max.Z;

    public readonly bool Intersects(in Bounds3 o) =>
        Min.X <= o.Max.X && Max.X >= o.Min.X &&
        Min.Y <= o.Max.Y && Max.Y >= o.Min.Y &&
        Min.Z <= o.Max.Z && Max.Z >= o.Min.Z;

    /// <summary>Slab test. Returns true if the ray hits within [0, +inf).</summary>
    public readonly bool Raycast(in Ray3 ray, out float tNear, out float tFar)
    {
        tNear = 0f; tFar = float.PositiveInfinity;
        for (int i = 0; i < 3; i++)
        {
            float o = MathUtil.Axis(ray.Origin, i), d = MathUtil.Axis(ray.Direction, i);
            float mn = MathUtil.Axis(Min, i), mx = MathUtil.Axis(Max, i);
            if (MathF.Abs(d) < 1e-12f)
            {
                if (o < mn || o > mx) return false;
            }
            else
            {
                float t1 = (mn - o) / d, t2 = (mx - o) / d;
                if (t1 > t2) (t1, t2) = (t2, t1);
                if (t1 > tNear) tNear = t1;
                if (t2 < tFar) tFar = t2;
                if (tNear > tFar) return false;
            }
        }
        return true;
    }

    public readonly Bounds3 Transformed(in Matrix4x4 m)
    {
        var r = Empty;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? Min.X : Max.X, (i & 2) == 0 ? Min.Y : Max.Y, (i & 4) == 0 ? Min.Z : Max.Z);
            r.Encapsulate(Vector3.Transform(c, m));
        }
        return r;
    }
}

/// <summary>Axis-aligned bounding box (2D).</summary>
public struct Bounds2
{
    public Vector2 Min, Max;
    public Bounds2(Vector2 min, Vector2 max) { Min = min; Max = max; }
    public static Bounds2 Empty => new(new Vector2(float.PositiveInfinity), new Vector2(float.NegativeInfinity));
    public readonly Vector2 Center => (Min + Max) * 0.5f;
    public readonly Vector2 Size => Max - Min;
    public void Encapsulate(Vector2 p) { Min = Vector2.Min(Min, p); Max = Vector2.Max(Max, p); }
    public void Encapsulate(in Bounds2 b) { Min = Vector2.Min(Min, b.Min); Max = Vector2.Max(Max, b.Max); }
    public readonly bool Contains(Vector2 p) => p.X >= Min.X && p.X <= Max.X && p.Y >= Min.Y && p.Y <= Max.Y;
    public readonly bool Intersects(in Bounds2 o) => Min.X <= o.Max.X && Max.X >= o.Min.X && Min.Y <= o.Max.Y && Max.Y >= o.Min.Y;
}
