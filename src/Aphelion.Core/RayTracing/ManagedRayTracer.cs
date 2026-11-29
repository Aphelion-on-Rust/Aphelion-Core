using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.RayTracing;

/// <summary>Pure C# BVH ray tracer. Slower than the native one but has no dependencies.</summary>
public sealed class ManagedRayTracer : IRayTracer
{
    struct Tri { public Vector3 V0, E1, E2; public int Mesh, Index; public Vector3 Centroid; }
    struct Node { public Vector3 Min, Max; public int Left, Count, Axis; }

    readonly List<Tri> _tris = new();
    Tri[] _sorted = Array.Empty<Tri>();
    Node[] _nodes = Array.Empty<Node>();
    int _nodeCount;
    bool _dirty = true;

    public string Backend => "managed (C# BVH)";
    public int TriangleCount => _tris.Count;

    public void Clear() { _tris.Clear(); _nodeCount = 0; _dirty = true; }

    public void AddMesh(Vector3[] vertices, int[] indices, in Matrix4x4 world, int meshId)
    {
        var w = new Vector3[vertices.Length];
        for (int i = 0; i < w.Length; i++) w[i] = Vector3.Transform(vertices[i], world);
        for (int t = 0; t + 2 < indices.Length; t += 3)
        {
            Vector3 a = w[indices[t]], b = w[indices[t + 1]], c = w[indices[t + 2]];
            _tris.Add(new Tri { V0 = a, E1 = b - a, E2 = c - a, Mesh = meshId, Index = t / 3, Centroid = (a + b + c) / 3f });
        }
        _dirty = true;
    }

    public void Build()
    {
        _dirty = false;
        int n = _tris.Count;
        _nodes = new Node[Math.Max(1, 2 * n)];
        _nodeCount = 0;
        if (n == 0) return;
        var order = new int[n];
        for (int i = 0; i < n; i++) order[i] = i;
        var tris = _tris.ToArray();
        BuildRec(tris, order, 0, n);
        _sorted = new Tri[n];
        for (int i = 0; i < n; i++) _sorted[i] = tris[order[i]];
    }

    int BuildRec(Tri[] tris, int[] order, int begin, int end)
    {
        int ni = _nodeCount++;
        var bb = Bounds3.Empty; var cb = Bounds3.Empty;
        for (int i = begin; i < end; i++)
        {
            ref readonly var t = ref tris[order[i]];
            bb.Encapsulate(t.V0); bb.Encapsulate(t.V0 + t.E1); bb.Encapsulate(t.V0 + t.E2);
            cb.Encapsulate(t.Centroid);
        }
        _nodes[ni].Min = bb.Min; _nodes[ni].Max = bb.Max;
        int count = end - begin;
        var ext = cb.Max - cb.Min;
        int axis = ext.X >= ext.Y && ext.X >= ext.Z ? 0 : (ext.Y >= ext.Z ? 1 : 2);
        if (count <= 4 || MathUtil.Axis(ext, axis) < 1e-9f)
        {
            _nodes[ni].Left = begin; _nodes[ni].Count = count; return ni;
        }
        // Median split on the longest centroid axis.
        var span = order.AsSpan(begin, count);
        span.Sort((a, b) => MathUtil.Axis(tris[a].Centroid, axis).CompareTo(MathUtil.Axis(tris[b].Centroid, axis)));
        int mid = begin + count / 2;
        _nodes[ni].Count = 0; _nodes[ni].Axis = axis;
        BuildRec(tris, order, begin, mid);                 // left child is always node ni + 1 (depth-first)
        int right = BuildRec(tris, order, mid, end);
        _nodes[ni].Left = right;                           // inner nodes store the RIGHT child index here
        return ni;
    }

    static bool HitTri(in Tri t, Vector3 o, Vector3 d, float tMin, float tMax, out float tt, out float u, out float v)
    {
        tt = u = v = 0f;
        var p = Vector3.Cross(d, t.E2);
        float det = Vector3.Dot(t.E1, p);
        if (MathF.Abs(det) < 1e-12f) return false;
        float inv = 1f / det;
        var s = o - t.V0;
        u = Vector3.Dot(s, p) * inv;
        if (u < 0f || u > 1f) return false;
        var q = Vector3.Cross(s, t.E1);
        v = Vector3.Dot(d, q) * inv;
        if (v < 0f || u + v > 1f) return false;
        tt = Vector3.Dot(t.E2, q) * inv;
        return tt >= tMin && tt <= tMax;
    }

    public bool Raycast(in Ray3 ray, float tMax, out RayHit hit, float tMin = 1e-4f) => Intersect(ray, tMin, tMax, false, out hit);
    public bool Occluded(in Ray3 ray, float tMax, float tMin = 1e-4f) => Intersect(ray, tMin, tMax, true, out _);

    bool Intersect(in Ray3 ray, float tMin, float tMax, bool anyHit, out RayHit hit)
    {
        hit = new RayHit { MeshId = -1, Triangle = -1 };
        if (_dirty) Build();
        if (_tris.Count == 0) return false;

        Vector3 o = ray.Origin, d = ray.Direction;
        float bestT = tMax; int bestTri = -1; float bu = 0, bv = 0;
        Span<int> stack = stackalloc int[128];
        int sp = 0; stack[sp++] = 0;

        while (sp > 0)
        {
            int ni = stack[--sp];
            ref readonly var n = ref _nodes[ni];
            if (!SlabHit(n.Min, n.Max, o, d, tMin, bestT)) continue;
            if (n.Count > 0)
            {
                for (int i = 0; i < n.Count; i++)
                {
                    if (HitTri(_sorted[n.Left + i], o, d, tMin, bestT, out float t, out float u, out float v))
                    {
                        bestT = t; bestTri = n.Left + i; bu = u; bv = v;
                        if (anyHit) goto done;
                    }
                }
            }
            else
            {
                int left = ni + 1;   // depth-first layout: left child directly follows its parent
                int right = n.Left;  // inner nodes store the right child index in Left
                stack[sp++] = right; stack[sp++] = left;
            }
        }
    done:
        if (bestTri < 0) return false;
        ref readonly var tri = ref _sorted[bestTri];
        var nrm = Vector3.Normalize(Vector3.Cross(tri.E1, tri.E2));
        if (Vector3.Dot(nrm, d) > 0) nrm = -nrm;
        hit = new RayHit { T = bestT, U = bu, V = bv, MeshId = tri.Mesh, Triangle = tri.Index, Normal = nrm, Point = o + d * bestT };
        return true;
    }

    static bool SlabHit(Vector3 mn, Vector3 mx, Vector3 o, Vector3 d, float tMin, float tMax)
    {
        float t0 = tMin, t1 = tMax;
        for (int a = 0; a < 3; a++)
        {
            float od = MathUtil.Axis(d, a), oo = MathUtil.Axis(o, a);
            float lo = MathUtil.Axis(mn, a), hi = MathUtil.Axis(mx, a);
            if (MathF.Abs(od) < 1e-20f) { if (oo < lo || oo > hi) return false; continue; }
            float inv = 1f / od, ta = (lo - oo) * inv, tb = (hi - oo) * inv;
            if (ta > tb) (ta, tb) = (tb, ta);
            if (ta > t0) t0 = ta;
            if (tb < t1) t1 = tb;
            if (t0 > t1) return false;
        }
        return true;
    }

    public int RaycastBatch(ReadOnlySpan<Ray3> rays, Span<RayHit> hits, float tMax, float tMin = 1e-4f)
    {
        if (hits.Length < rays.Length) throw new ArgumentException("hits span is shorter than rays.");
        if (_dirty) Build();
        int count = 0;
        for (int i = 0; i < rays.Length; i++)
            if (Intersect(rays[i], tMin, tMax, false, out hits[i])) count++;
        return count;
    }

    public void Dispose() { }
}
