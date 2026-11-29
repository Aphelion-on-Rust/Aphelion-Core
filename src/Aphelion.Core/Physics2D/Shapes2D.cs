using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics2D;

public interface IConvexShape2D
{
    Vector2 Support(Vector2 localDirection);
    Bounds2 LocalBounds { get; }
}

public sealed class CircleShape2D : IConvexShape2D
{
    public float Radius { get; }
    public CircleShape2D(float r) { Radius = r; }
    public Vector2 Support(Vector2 d) => MathUtil.SafeNormalize(d, Vector2.UnitX) * Radius;
    public Bounds2 LocalBounds => new(new Vector2(-Radius), new Vector2(Radius));
}

public sealed class BoxShape2D : IConvexShape2D
{
    public Vector2 HalfExtents { get; }
    public BoxShape2D(Vector2 half) { HalfExtents = half; }
    public Vector2 Support(Vector2 d) => new(d.X >= 0 ? HalfExtents.X : -HalfExtents.X, d.Y >= 0 ? HalfExtents.Y : -HalfExtents.Y);
    public Bounds2 LocalBounds => new(-HalfExtents, HalfExtents);
}

/// <summary>Capsule along local Y. HalfLength is half the straight section.</summary>
public sealed class CapsuleShape2D : IConvexShape2D
{
    public float Radius { get; }
    public float HalfLength { get; }
    public CapsuleShape2D(float radius, float halfLength) { Radius = radius; HalfLength = halfLength; }
    public Vector2 Support(Vector2 d) => new Vector2(0, d.Y >= 0 ? HalfLength : -HalfLength) + MathUtil.SafeNormalize(d, Vector2.UnitX) * Radius;
    public Bounds2 LocalBounds => new(new Vector2(-Radius, -HalfLength - Radius), new Vector2(Radius, HalfLength + Radius));
}

public sealed class PolygonShape2D : IConvexShape2D
{
    public Vector2[] Vertices { get; }
    Bounds2 _b;
    public PolygonShape2D(Vector2[] convexVertices)
    {
        if (convexVertices.Length < 3) throw new ArgumentException("Polygon needs 3+ vertices.");
        Vertices = convexVertices;
        var b = Bounds2.Empty; foreach (var v in convexVertices) b.Encapsulate(v);
        _b = b;
    }
    public static PolygonShape2D Regular(int sides, float radius)
    {
        var v = new Vector2[sides];
        for (int i = 0; i < sides; i++) { float a = MathUtil.Pi * 2f * i / sides; v[i] = new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius; }
        return new PolygonShape2D(v);
    }
    public Vector2 Support(Vector2 d)
    {
        float best = float.NegativeInfinity; var bp = Vertices[0];
        foreach (var v in Vertices) { float s = Vector2.Dot(v, d); if (s > best) { best = s; bp = v; } }
        return bp;
    }
    public Bounds2 LocalBounds => _b;
}

public sealed class SegmentShape2D : IConvexShape2D
{
    public Vector2 A { get; }
    public Vector2 B { get; }
    public SegmentShape2D(Vector2 a, Vector2 b) { A = a; B = b; }
    public Vector2 Support(Vector2 d) => Vector2.Dot(A, d) >= Vector2.Dot(B, d) ? A : B;
    public Bounds2 LocalBounds => new(Vector2.Min(A, B), Vector2.Max(A, B));
}

public readonly struct ShapeInstance2D
{
    public readonly IConvexShape2D Shape;
    public readonly Vector2 Position;
    public readonly float Rotation; // radians
    public readonly float Scale;

    public ShapeInstance2D(IConvexShape2D shape, Vector2 position, float rotation, float scale = 1f)
    { Shape = shape; Position = position; Rotation = rotation; Scale = scale; }

    public Vector2 Support(Vector2 worldDir) =>
        MathUtil.Rotate(Shape.Support(MathUtil.Rotate(worldDir, -Rotation)) * Scale, Rotation) + Position;

    public Bounds2 Bounds => new(
        new Vector2(Support(-Vector2.UnitX).X, Support(-Vector2.UnitY).Y),
        new Vector2(Support(Vector2.UnitX).X, Support(Vector2.UnitY).Y));
}

public struct Contact2D
{
    /// <summary>Unit normal from A toward B.</summary>
    public Vector2 Normal;
    public float Depth;
    public Vector2 Point;
}

/// <summary>2D GJK + EPA. Not thread-safe (scratch buffers).</summary>
public sealed class GjkEpa2D
{
    struct SP { public Vector2 V, A, B; }
    readonly SP[] _s = new SP[3];
    int _n;
    readonly List<SP> _poly = new();

    static SP Support(in ShapeInstance2D a, in ShapeInstance2D b, Vector2 d)
    {
        var pa = a.Support(d); var pb = b.Support(-d);
        return new SP { V = pa - pb, A = pa, B = pb };
    }

    void Push(SP p)
    {
        for (int i = Math.Min(_n, 2); i > 0; i--) _s[i] = _s[i - 1];
        _s[0] = p; _n = Math.Min(_n + 1, 3);
    }

    public bool Intersects(in ShapeInstance2D a, in ShapeInstance2D b) => RunGjk(a, b);

    public bool Collide(in ShapeInstance2D a, in ShapeInstance2D b, out Contact2D c)
    {
        c = default;
        return RunGjk(a, b) && RunEpa(a, b, out c);
    }

    bool RunGjk(in ShapeInstance2D a, in ShapeInstance2D b)
    {
        var dir = b.Position - a.Position;
        if (dir.LengthSquared() < 1e-12f) dir = Vector2.UnitX;
        _n = 0;
        Push(Support(a, b, dir));
        dir = -_s[0].V;
        if (dir.LengthSquared() < 1e-12f) dir = Vector2.UnitY;
        for (int i = 0; i < 40; i++)
        {
            var p = Support(a, b, dir);
            if (Vector2.Dot(p.V, dir) < 0f) return false;
            Push(p);
            if (Next(ref dir)) return true;
        }
        return false;
    }

    bool Next(ref Vector2 dir)
    {
        if (_n == 2)
        {
            Vector2 a = _s[0].V, b = _s[1].V;
            var ab = b - a; var ao = -a;
            var perp = MathUtil.Perp(ab);
            if (Vector2.Dot(perp, ao) < 0f) perp = -perp;
            dir = perp;
            return false;
        }
        {
            Vector2 a = _s[0].V, b = _s[1].V, c = _s[2].V;
            var ab = b - a; var ac = c - a; var ao = -a;
            var abP = MathUtil.Perp(ab); if (Vector2.Dot(abP, ac) > 0f) abP = -abP;   // away from c
            var acP = MathUtil.Perp(ac); if (Vector2.Dot(acP, ab) > 0f) acP = -acP;   // away from b
            if (Vector2.Dot(abP, ao) > 0f) { _n = 2; dir = abP; return false; }       // keep {a,b}
            if (Vector2.Dot(acP, ao) > 0f) { _s[1] = _s[2]; _n = 2; dir = acP; return false; } // keep {a,c}
            return true;
        }
    }

    bool RunEpa(in ShapeInstance2D a, in ShapeInstance2D b, out Contact2D contact)
    {
        contact = default;
        if (_n < 3) return false;
        _poly.Clear(); _poly.Add(_s[0]); _poly.Add(_s[1]); _poly.Add(_s[2]);
        float area = MathUtil.Cross(_poly[1].V - _poly[0].V, _poly[2].V - _poly[0].V);
        if (MathF.Abs(area) < 1e-10f) return false;
        if (area < 0f) (_poly[1], _poly[2]) = (_poly[2], _poly[1]); // make CCW

        int bestI = 0; float bestD = float.MaxValue; Vector2 bestN = Vector2.UnitX;
        for (int iter = 0; iter < 48; iter++)
        {
            bestD = float.MaxValue;
            for (int i = 0; i < _poly.Count; i++)
            {
                var p = _poly[i].V; var q = _poly[(i + 1) % _poly.Count].V;
                var e = q - p;
                if (e.LengthSquared() < 1e-14f) continue;
                var n = Vector2.Normalize(new Vector2(e.Y, -e.X)); // outward for CCW
                float d = Vector2.Dot(n, p);
                if (d < 0f) { n = -n; d = -d; }
                if (d < bestD) { bestD = d; bestN = n; bestI = i; }
            }
            if (bestD == float.MaxValue) return false;
            var sp = Support(a, b, bestN);
            if (Vector2.Dot(sp.V, bestN) - bestD < 1e-4f) break;
            _poly.Insert(bestI + 1, sp);
        }

        var p0 = _poly[bestI]; var p1 = _poly[(bestI + 1) % _poly.Count];
        var edge = p1.V - p0.V;
        float t = Vector2.Dot(-p0.V, edge) / MathF.Max(Vector2.Dot(edge, edge), 1e-12f);
        t = MathUtil.Clamp(t, 0f, 1f);
        var pa = Vector2.Lerp(p0.A, p1.A, t); var pb = Vector2.Lerp(p0.B, p1.B, t);
        contact = new Contact2D { Normal = bestN, Depth = bestD, Point = (pa + pb) * 0.5f };
        return true;
    }
}
