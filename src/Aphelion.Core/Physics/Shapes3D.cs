using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics;

/// <summary>A convex shape described by its support function (farthest point in a direction), in local space.</summary>
public interface IConvexShape3D
{
    Vector3 Support(Vector3 localDirection);
    Bounds3 LocalBounds { get; }
}

/// <summary>Shapes that can provide a triangle soup (3 vertices per triangle) for ray casting.</summary>
public interface ITriangulated
{
    Vector3[] TriangleSoup { get; }
}

public sealed class SphereShape : IConvexShape3D
{
    public float Radius { get; }
    public SphereShape(float radius) { Radius = radius; }
    public Vector3 Support(Vector3 d) => MathUtil.SafeNormalize(d, Vector3.UnitX) * Radius;
    public Bounds3 LocalBounds => Bounds3.FromCenterExtents(Vector3.Zero, new Vector3(Radius));
}

public sealed class BoxShape : IConvexShape3D
{
    public Vector3 HalfExtents { get; }
    public BoxShape(Vector3 halfExtents) { HalfExtents = halfExtents; }
    public Vector3 Support(Vector3 d) => new(
        d.X >= 0 ? HalfExtents.X : -HalfExtents.X,
        d.Y >= 0 ? HalfExtents.Y : -HalfExtents.Y,
        d.Z >= 0 ? HalfExtents.Z : -HalfExtents.Z);
    public Bounds3 LocalBounds => Bounds3.FromCenterExtents(Vector3.Zero, HalfExtents);
}

/// <summary>Capsule along the local Y axis. <see cref="HalfHeight"/> is half the length of the straight section (without the caps).</summary>
public sealed class CapsuleShape : IConvexShape3D, ITriangulated
{
    public float Radius { get; }
    public float HalfHeight { get; }
    Vector3[]? _soup;
    public CapsuleShape(float radius, float halfHeight) { Radius = radius; HalfHeight = halfHeight; }
    public Vector3 Support(Vector3 d) =>
        new Vector3(0, d.Y >= 0 ? HalfHeight : -HalfHeight, 0) + MathUtil.SafeNormalize(d, Vector3.UnitX) * Radius;
    public Bounds3 LocalBounds => Bounds3.FromCenterExtents(Vector3.Zero, new Vector3(Radius, HalfHeight + Radius, Radius));
    public Vector3[] TriangleSoup => _soup ??= ShapeMeshing.Capsule(Radius, HalfHeight, 16, 6);
}

public sealed class CylinderShape : IConvexShape3D, ITriangulated
{
    public float Radius { get; }
    public float HalfHeight { get; }
    Vector3[]? _soup;
    public CylinderShape(float radius, float halfHeight) { Radius = radius; HalfHeight = halfHeight; }
    public Vector3 Support(Vector3 d)
    {
        var r = MathUtil.SafeNormalize(new Vector2(d.X, d.Z), Vector2.Zero) * Radius;
        return new Vector3(r.X, d.Y >= 0 ? HalfHeight : -HalfHeight, r.Y);
    }
    public Bounds3 LocalBounds => Bounds3.FromCenterExtents(Vector3.Zero, new Vector3(Radius, HalfHeight, Radius));
    public Vector3[] TriangleSoup => _soup ??= ShapeMeshing.Cylinder(Radius, HalfHeight, 24);
}

/// <summary>Cone with its base at -HalfHeight and apex at +HalfHeight.</summary>
public sealed class ConeShape : IConvexShape3D, ITriangulated
{
    public float Radius { get; }
    public float HalfHeight { get; }
    Vector3[]? _soup;
    public ConeShape(float radius, float halfHeight) { Radius = radius; HalfHeight = halfHeight; }
    public Vector3 Support(Vector3 d)
    {
        var apex = new Vector3(0, HalfHeight, 0);
        var r = MathUtil.SafeNormalize(new Vector2(d.X, d.Z), Vector2.Zero) * Radius;
        var rim = new Vector3(r.X, -HalfHeight, r.Y);
        return Vector3.Dot(d, apex) >= Vector3.Dot(d, rim) ? apex : rim;
    }
    public Bounds3 LocalBounds => Bounds3.FromCenterExtents(Vector3.Zero, new Vector3(Radius, HalfHeight, Radius));
    public Vector3[] TriangleSoup => _soup ??= ShapeMeshing.Cone(Radius, HalfHeight, 24);
}

/// <summary>Convex polygon (in the local XZ plane) extruded along Y: triangular, hexagonal, any convex prism.</summary>
public sealed class PrismShape : IConvexShape3D, ITriangulated
{
    public Vector2[] Polygon { get; }
    public float HalfHeight { get; }
    Vector3[]? _soup;
    Bounds3 _bounds;

    public PrismShape(Vector2[] convexPolygon, float halfHeight)
    {
        if (convexPolygon.Length < 3) throw new ArgumentException("A prism needs at least 3 polygon vertices.");
        Polygon = convexPolygon; HalfHeight = halfHeight;
        var b = Bounds3.Empty;
        foreach (var p in convexPolygon) { b.Encapsulate(new Vector3(p.X, -halfHeight, p.Y)); b.Encapsulate(new Vector3(p.X, halfHeight, p.Y)); }
        _bounds = b;
    }

    /// <summary>Regular n-gon prism, e.g. sides=3 triangular, sides=6 hexagonal.</summary>
    public static PrismShape Regular(int sides, float radius, float halfHeight)
    {
        var poly = new Vector2[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = MathUtil.Pi * 2f * i / sides;
            poly[i] = new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
        }
        return new PrismShape(poly, halfHeight);
    }

    public Vector3 Support(Vector3 d)
    {
        float best = float.NegativeInfinity; var bp = Vector3.Zero;
        float y = d.Y >= 0 ? HalfHeight : -HalfHeight;
        foreach (var p in Polygon)
        {
            float s = p.X * d.X + p.Y * d.Z;
            if (s > best) { best = s; bp = new Vector3(p.X, y, p.Y); }
        }
        return bp;
    }
    public Bounds3 LocalBounds => _bounds;
    public Vector3[] TriangleSoup => _soup ??= ShapeMeshing.Prism(Polygon, HalfHeight);
}

/// <summary>Convex hull of a point cloud (the points must already be convex or the result is their hull).</summary>
public sealed class ConvexHullShape : IConvexShape3D
{
    public Vector3[] Points { get; }
    Bounds3 _bounds;
    public ConvexHullShape(Vector3[] points)
    {
        if (points.Length == 0) throw new ArgumentException("Empty point cloud.");
        Points = points;
        var b = Bounds3.Empty;
        foreach (var p in points) b.Encapsulate(p);
        _bounds = b;
    }
    public Vector3 Support(Vector3 d)
    {
        float best = float.NegativeInfinity; var bp = Points[0];
        for (int i = 0; i < Points.Length; i++)
        {
            float s = Vector3.Dot(Points[i], d);
            if (s > best) { best = s; bp = Points[i]; }
        }
        return bp;
    }
    public Bounds3 LocalBounds => _bounds;
}

public sealed class TriangleShape : IConvexShape3D, ITriangulated
{
    public Vector3 A { get; }
    public Vector3 B { get; }
    public Vector3 C { get; }
    Bounds3 _bounds;
    Vector3[]? _soup;
    public TriangleShape(Vector3 a, Vector3 b, Vector3 c)
    {
        A = a; B = b; C = c;
        var bb = Bounds3.Empty; bb.Encapsulate(a); bb.Encapsulate(b); bb.Encapsulate(c);
        _bounds = bb;
    }
    public Vector3 Support(Vector3 d)
    {
        float da = Vector3.Dot(A, d), db = Vector3.Dot(B, d), dc = Vector3.Dot(C, d);
        return da >= db && da >= dc ? A : (db >= dc ? B : C);
    }
    public Bounds3 LocalBounds => _bounds;
    public Vector3[] TriangleSoup => _soup ??= new[] { A, B, C };
}

/// <summary>A shape placed in the world. Only uniform scale is supported in v0.0.1.</summary>
public readonly struct ShapeInstance3D
{
    public readonly IConvexShape3D Shape;
    public readonly Vector3 Position;
    public readonly Quaternion Rotation;
    public readonly float Scale;

    public ShapeInstance3D(IConvexShape3D shape, Vector3 position, Quaternion rotation, float scale = 1f)
    {
        Shape = shape; Position = position; Rotation = rotation; Scale = scale;
    }

    public Vector3 Support(Vector3 worldDir)
    {
        var local = Vector3.Transform(worldDir, Quaternion.Conjugate(Rotation));
        return Vector3.Transform(Shape.Support(local) * Scale, Rotation) + Position;
    }

    /// <summary>Tight world AABB (exact for convex shapes, via six support queries).</summary>
    public Bounds3 Bounds
    {
        get
        {
            var min = new Vector3(Support(-Vector3.UnitX).X, Support(-Vector3.UnitY).Y, Support(-Vector3.UnitZ).Z);
            var max = new Vector3(Support(Vector3.UnitX).X, Support(Vector3.UnitY).Y, Support(Vector3.UnitZ).Z);
            return new Bounds3(min, max);
        }
    }
}

/// <summary>Triangle-soup generators used for ray casting round shapes.</summary>
public static class ShapeMeshing
{
    public static Vector3[] Cylinder(float r, float hh, int seg)
    {
        var t = new List<Vector3>();
        for (int i = 0; i < seg; i++)
        {
            float a0 = MathUtil.Pi * 2f * i / seg, a1 = MathUtil.Pi * 2f * (i + 1) / seg;
            Vector3 b0 = new(MathF.Cos(a0) * r, -hh, MathF.Sin(a0) * r), b1 = new(MathF.Cos(a1) * r, -hh, MathF.Sin(a1) * r);
            Vector3 t0 = new(b0.X, hh, b0.Z), t1 = new(b1.X, hh, b1.Z);
            t.AddRange(new[] { b0, b1, t1, b0, t1, t0 });
            t.AddRange(new[] { new Vector3(0, hh, 0), t0, t1 });
            t.AddRange(new[] { new Vector3(0, -hh, 0), b1, b0 });
        }
        return t.ToArray();
    }

    public static Vector3[] Cone(float r, float hh, int seg)
    {
        var t = new List<Vector3>();
        var apex = new Vector3(0, hh, 0);
        for (int i = 0; i < seg; i++)
        {
            float a0 = MathUtil.Pi * 2f * i / seg, a1 = MathUtil.Pi * 2f * (i + 1) / seg;
            Vector3 b0 = new(MathF.Cos(a0) * r, -hh, MathF.Sin(a0) * r), b1 = new(MathF.Cos(a1) * r, -hh, MathF.Sin(a1) * r);
            t.AddRange(new[] { b0, b1, apex });
            t.AddRange(new[] { new Vector3(0, -hh, 0), b1, b0 });
        }
        return t.ToArray();
    }

    public static Vector3[] Capsule(float r, float hh, int seg, int rings)
    {
        // rows of rings from the top pole down to the bottom pole
        var rows = new List<(float y, float rad)>();
        for (int k = 0; k <= rings; k++) { float phi = MathUtil.Pi * 0.5f * k / rings; rows.Add((hh + r * MathF.Cos(phi), r * MathF.Sin(phi))); }
        for (int k = 0; k <= rings; k++) { float phi = MathUtil.Pi * 0.5f + MathUtil.Pi * 0.5f * k / rings; rows.Add((-hh + r * MathF.Cos(phi), r * MathF.Sin(phi))); }
        var t = new List<Vector3>();
        for (int k = 0; k + 1 < rows.Count; k++)
            for (int i = 0; i < seg; i++)
            {
                float a0 = MathUtil.Pi * 2f * i / seg, a1 = MathUtil.Pi * 2f * (i + 1) / seg;
                Vector3 p00 = new(MathF.Cos(a0) * rows[k].rad, rows[k].y, MathF.Sin(a0) * rows[k].rad);
                Vector3 p01 = new(MathF.Cos(a1) * rows[k].rad, rows[k].y, MathF.Sin(a1) * rows[k].rad);
                Vector3 p10 = new(MathF.Cos(a0) * rows[k + 1].rad, rows[k + 1].y, MathF.Sin(a0) * rows[k + 1].rad);
                Vector3 p11 = new(MathF.Cos(a1) * rows[k + 1].rad, rows[k + 1].y, MathF.Sin(a1) * rows[k + 1].rad);
                t.AddRange(new[] { p00, p10, p11, p00, p11, p01 });
            }
        return t.ToArray();
    }

    public static Vector3[] Prism(Vector2[] poly, float hh)
    {
        var t = new List<Vector3>();
        int n = poly.Length;
        for (int i = 1; i + 1 < n; i++)
        {
            t.AddRange(new[] { new Vector3(poly[0].X, hh, poly[0].Y), new Vector3(poly[i].X, hh, poly[i].Y), new Vector3(poly[i + 1].X, hh, poly[i + 1].Y) });
            t.AddRange(new[] { new Vector3(poly[0].X, -hh, poly[0].Y), new Vector3(poly[i + 1].X, -hh, poly[i + 1].Y), new Vector3(poly[i].X, -hh, poly[i].Y) });
        }
        for (int i = 0; i < n; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % n];
            Vector3 b0 = new(a.X, -hh, a.Y), b1 = new(b.X, -hh, b.Y), t0 = new(a.X, hh, a.Y), t1 = new(b.X, hh, b.Y);
            t.AddRange(new[] { b0, b1, t1, b0, t1, t0 });
        }
        return t.ToArray();
    }
}
