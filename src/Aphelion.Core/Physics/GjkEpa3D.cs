using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics;

public struct Contact3D
{
    /// <summary>Unit normal pointing from shape A toward shape B.</summary>
    public Vector3 Normal;
    public float Depth;
    public Vector3 Point;
}

/// <summary>
/// GJK overlap test + EPA penetration depth for any two convex shapes (via support functions).
/// Instances hold scratch buffers and are NOT thread-safe; use one per thread / physics world.
/// </summary>
public sealed class GjkEpa3D
{
    struct SP { public Vector3 V, A, B; }

    readonly SP[] _s = new SP[4];
    int _n;
    readonly List<SP> _poly = new();
    readonly List<int> _faces = new();
    readonly List<Vector3> _fn = new();
    readonly List<float> _fd = new();
    readonly List<(int a, int b)> _edges = new();

    static SP Support(in ShapeInstance3D a, in ShapeInstance3D b, Vector3 dir)
    {
        var pa = a.Support(dir);
        var pb = b.Support(-dir);
        return new SP { V = pa - pb, A = pa, B = pb };
    }

    public bool Intersects(in ShapeInstance3D a, in ShapeInstance3D b) => RunGjk(a, b);

    public bool Collide(in ShapeInstance3D a, in ShapeInstance3D b, out Contact3D contact)
    {
        contact = default;
        if (!RunGjk(a, b)) return false;
        return RunEpa(a, b, out contact);
    }

    // ------------------------------------------------------------------ GJK
    void Push(SP p)
    {
        for (int i = Math.Min(_n, 3); i > 0; i--) _s[i] = _s[i - 1];
        _s[0] = p;
        _n = Math.Min(_n + 1, 4);
    }

    bool RunGjk(in ShapeInstance3D a, in ShapeInstance3D b)
    {
        var dir = b.Position - a.Position;
        if (dir.LengthSquared() < 1e-12f) dir = Vector3.UnitX;
        _n = 0;
        Push(Support(a, b, dir));
        dir = -_s[0].V;
        if (dir.LengthSquared() < 1e-12f) dir = Vector3.UnitY;

        for (int i = 0; i < 64; i++)
        {
            var p = Support(a, b, dir);
            if (Vector3.Dot(p.V, dir) < 0f) return false;
            Push(p);
            if (NextSimplex(ref dir)) return true;
            if (dir.LengthSquared() < 1e-14f) return _n >= 4; // origin on the simplex: touching
        }
        return false;
    }

    bool NextSimplex(ref Vector3 dir) => _n switch
    {
        2 => Line(ref dir),
        3 => Triangle(ref dir),
        _ => Tetra(ref dir)
    };

    bool Line(ref Vector3 dir)
    {
        Vector3 a = _s[0].V, b = _s[1].V;
        var ab = b - a; var ao = -a;
        if (Vector3.Dot(ab, ao) > 0f) dir = Vector3.Cross(Vector3.Cross(ab, ao), ab);
        else { _n = 1; dir = ao; }
        return false;
    }

    bool Triangle(ref Vector3 dir)
    {
        Vector3 a = _s[0].V, b = _s[1].V, c = _s[2].V;
        var ab = b - a; var ac = c - a; var ao = -a;
        var abc = Vector3.Cross(ab, ac);

        if (Vector3.Dot(Vector3.Cross(abc, ac), ao) > 0f)
        {
            if (Vector3.Dot(ac, ao) > 0f)
            {
                _s[1] = _s[2]; _n = 2;
                dir = Vector3.Cross(Vector3.Cross(ac, ao), ac);
            }
            else { _n = 2; return Line(ref dir); }
        }
        else if (Vector3.Dot(Vector3.Cross(ab, abc), ao) > 0f)
        {
            _n = 2; return Line(ref dir);
        }
        else if (Vector3.Dot(abc, ao) > 0f) dir = abc;
        else { (_s[1], _s[2]) = (_s[2], _s[1]); dir = -abc; }
        return false;
    }

    bool Tetra(ref Vector3 dir)
    {
        Vector3 a = _s[0].V, b = _s[1].V, c = _s[2].V, d = _s[3].V;
        var ab = b - a; var ac = c - a; var ad = d - a; var ao = -a;
        var abc = Vector3.Cross(ab, ac);
        var acd = Vector3.Cross(ac, ad);
        var adb = Vector3.Cross(ad, ab);

        if (Vector3.Dot(abc, ao) > 0f) { _n = 3; return Triangle(ref dir); }
        if (Vector3.Dot(acd, ao) > 0f) { _s[1] = _s[2]; _s[2] = _s[3]; _n = 3; return Triangle(ref dir); }
        if (Vector3.Dot(adb, ao) > 0f) { var tb = _s[1]; _s[1] = _s[3]; _s[2] = tb; _n = 3; return Triangle(ref dir); }
        return true;
    }

    // ------------------------------------------------------------------ EPA
    void AddFaceNormal(int ia, int ib, int ic)
    {
        Vector3 a = _poly[ia].V, b = _poly[ib].V, c = _poly[ic].V;
        var n = Vector3.Cross(b - a, c - a);
        float len = n.Length();
        if (len < 1e-9f) { _fn.Add(Vector3.UnitY); _fd.Add(float.MaxValue); return; }
        n /= len;
        float d = Vector3.Dot(n, a);
        if (d < 0f) { n = -n; d = -d; }
        _fn.Add(n); _fd.Add(d);
    }

    void AddUniqueEdge(int a, int b)
    {
        for (int i = 0; i < _edges.Count; i++)
            if (_edges[i].a == b && _edges[i].b == a) { _edges.RemoveAt(i); return; }
        _edges.Add((a, b));
    }

    bool RunEpa(in ShapeInstance3D a, in ShapeInstance3D b, out Contact3D contact)
    {
        contact = default;
        if (_n < 4) return false;

        _poly.Clear(); _faces.Clear(); _fn.Clear(); _fd.Clear();
        for (int i = 0; i < 4; i++) _poly.Add(_s[i]);
        _faces.AddRange(new[] { 0, 1, 2, 0, 3, 1, 0, 2, 3, 1, 3, 2 });
        for (int f = 0; f < 4; f++) AddFaceNormal(_faces[f * 3], _faces[f * 3 + 1], _faces[f * 3 + 2]);

        int minFace = 0;
        for (int iter = 0; iter < 64; iter++)
        {
            minFace = 0;
            for (int i = 1; i < _fd.Count; i++) if (_fd[i] < _fd[minFace]) minFace = i;
            float minD = _fd[minFace];
            if (minD == float.MaxValue) return false;
            var n = _fn[minFace];

            var sp = Support(a, b, n);
            float sd = Vector3.Dot(n, sp.V);
            if (sd - minD < 1e-4f) break;

            _edges.Clear();
            for (int i = _fd.Count - 1; i >= 0; i--)
            {
                if (Vector3.Dot(_fn[i], sp.V - _poly[_faces[i * 3]].V) > 1e-6f)
                {
                    int f0 = _faces[i * 3], f1 = _faces[i * 3 + 1], f2 = _faces[i * 3 + 2];
                    AddUniqueEdge(f0, f1); AddUniqueEdge(f1, f2); AddUniqueEdge(f2, f0);
                    _faces.RemoveRange(i * 3, 3); _fn.RemoveAt(i); _fd.RemoveAt(i);
                }
            }
            if (_edges.Count == 0) break;

            int ni = _poly.Count;
            _poly.Add(sp);
            foreach (var (e1, e2) in _edges)
            {
                _faces.Add(e1); _faces.Add(e2); _faces.Add(ni);
                AddFaceNormal(e1, e2, ni);
            }
            if (_fd.Count == 0) return false;
        }

        minFace = 0;
        for (int i = 1; i < _fd.Count; i++) if (_fd[i] < _fd[minFace]) minFace = i;
        if (_fd[minFace] == float.MaxValue) return false;

        var nrm = _fn[minFace];
        float depth = _fd[minFace];
        var p0 = _poly[_faces[minFace * 3]]; var p1 = _poly[_faces[minFace * 3 + 1]]; var p2 = _poly[_faces[minFace * 3 + 2]];
        var proj = nrm * depth;
        Barycentric(proj, p0.V, p1.V, p2.V, out float u, out float v, out float w);
        var pa = p0.A * u + p1.A * v + p2.A * w;
        var pb = p0.B * u + p1.B * v + p2.B * w;
        contact = new Contact3D { Normal = nrm, Depth = depth, Point = (pa + pb) * 0.5f };
        return true;
    }

    static void Barycentric(Vector3 p, Vector3 a, Vector3 b, Vector3 c, out float u, out float v, out float w)
    {
        var v0 = b - a; var v1 = c - a; var v2 = p - a;
        float d00 = Vector3.Dot(v0, v0), d01 = Vector3.Dot(v0, v1), d11 = Vector3.Dot(v1, v1);
        float d20 = Vector3.Dot(v2, v0), d21 = Vector3.Dot(v2, v1);
        float denom = d00 * d11 - d01 * d01;
        if (MathF.Abs(denom) < 1e-12f) { u = 1; v = 0; w = 0; return; }
        v = (d11 * d20 - d01 * d21) / denom;
        w = (d00 * d21 - d01 * d20) / denom;
        u = 1f - v - w;
    }
}
