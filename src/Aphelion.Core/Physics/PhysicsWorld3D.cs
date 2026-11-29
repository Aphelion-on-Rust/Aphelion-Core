using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics;

public struct RaycastHit3D
{
    public Collider3D Collider;
    public float Distance;
    public Vector3 Point;
    public Vector3 Normal;
}

public sealed class PhysicsWorld3D : ISceneSystem
{
    sealed class Pair { public Collider3D A = null!, B = null!; public Contact3D C; public bool Trigger; }

    readonly List<Collider3D> _colliders = new();
    readonly List<Rigidbody3D> _bodies = new();
    readonly GjkEpa3D _gjk = new();
    readonly uint[] _layerMatrix = new uint[32];
    Dictionary<long, Pair> _prev = new(), _cur = new();

    public int Order => 0;
    public Vector3 Gravity { get; set; } = new(0, -9.81f, 0);
    /// <summary>Contact resolution passes per step.</summary>
    public int SolverIterations { get; set; } = 4;
    public int ColliderCount => _colliders.Count;

    public PhysicsWorld3D() { Array.Fill(_layerMatrix, uint.MaxValue); }

    public void Initialize(Scene scene) { }
    public void Shutdown() { _colliders.Clear(); _bodies.Clear(); }
    public void Update(float dt) { }

    internal void Register(Collider3D c) { if (!_colliders.Contains(c)) _colliders.Add(c); }
    internal void Unregister(Collider3D c) => _colliders.Remove(c);
    internal void Register(Rigidbody3D r) { if (!_bodies.Contains(r)) _bodies.Add(r); }
    internal void Unregister(Rigidbody3D r) => _bodies.Remove(r);

    public void SetLayerCollision(int a, int b, bool collide)
    {
        if (collide) { _layerMatrix[a] |= 1u << b; _layerMatrix[b] |= 1u << a; }
        else { _layerMatrix[a] &= ~(1u << b); _layerMatrix[b] &= ~(1u << a); }
    }
    public bool GetLayerCollision(int a, int b) => ((_layerMatrix[a] >> b) & 1u) != 0;

    public void FixedUpdate(float dt)
    {
        foreach (var rb in _bodies) if (rb.IsActive) rb.Integrate(dt, Gravity);

        _cur.Clear();
        for (int it = 0; it < Math.Max(1, SolverIterations); it++)
            DetectAndResolve(first: it == 0);
        DispatchEvents();
        (_prev, _cur) = (_cur, _prev);
    }

    bool Narrow(Collider3D a, Collider3D b, out Contact3D best)
    {
        best = default; bool found = false;
        for (int i = 0; i < a.PartCount; i++)
        {
            var ia = a.GetWorldPart(i);
            Bounds3? ba = a.PartCount > 1 ? ia.Bounds : null;
            for (int j = 0; j < b.PartCount; j++)
            {
                var ib = b.GetWorldPart(j);
                if (ba.HasValue && !ba.Value.Intersects(ib.Bounds)) continue;
                if (_gjk.Collide(ia, ib, out var c) && (!found || c.Depth > best.Depth)) { best = c; found = true; }
            }
        }
        return found;
    }

    void DetectAndResolve(bool first)
    {
        int n = _colliders.Count;
        for (int i = 0; i < n; i++)
        {
            var a = _colliders[i];
            if (!a.IsActive) continue;
            var rba = a.Body;
            for (int j = i + 1; j < n; j++)
            {
                var b = _colliders[j];
                if (!b.IsActive || a.Entity == b.Entity) continue;
                var rbb = b.Body;
                if (rba == null && rbb == null) continue;
                bool trigger = a.IsTrigger || b.IsTrigger;
                bool dynA = rba != null && !rba.IsKinematic, dynB = rbb != null && !rbb.IsKinematic;
                if (!trigger && !dynA && !dynB) continue;
                if (!GetLayerCollision(a.Entity.Layer, b.Entity.Layer)) continue;
                if (!a.WorldBounds.Intersects(b.WorldBounds)) continue;
                if (!Narrow(a, b, out var c)) continue;

                if (first)
                {
                    long key = ((long)Math.Min(a.ColliderId, b.ColliderId) << 32) | (uint)Math.Max(a.ColliderId, b.ColliderId);
                    _cur[key] = new Pair { A = a, B = b, C = c, Trigger = trigger };
                }
                if (!trigger) Resolve(a, b, rba, rbb, dynA, dynB, c);
            }
        }
    }

    static void Resolve(Collider3D a, Collider3D b, Rigidbody3D? rba, Rigidbody3D? rbb, bool dynA, bool dynB, in Contact3D c)
    {
        float invA = dynA ? rba!.InverseMass : 0f, invB = dynB ? rbb!.InverseMass : 0f;
        float total = invA + invB;
        if (total <= 0f) return;
        var n = c.Normal;

        const float slop = 0.005f, percent = 0.8f;
        float corr = MathF.Max(c.Depth - slop, 0f) / total * percent;
        if (dynA) a.Transform.WorldPosition -= n * corr * invA;
        if (dynB) b.Transform.WorldPosition += n * corr * invB;

        var va = rba?.Velocity ?? Vector3.Zero; var vb = rbb?.Velocity ?? Vector3.Zero;
        float vn = Vector3.Dot(vb - va, n);
        if (vn >= 0f) return;

        float e = PhysicsMaterial.CombineRestitution(a.Material, b.Material);
        if (-vn < 1.0f) e = 0f;
        float j = -(1f + e) * vn / total;
        va -= n * (j * invA); vb += n * (j * invB);

        var rv = vb - va;
        var vt = rv - n * Vector3.Dot(rv, n);
        float tl = vt.Length();
        if (tl > 1e-6f)
        {
            float mu = PhysicsMaterial.CombineFriction(a.Material, b.Material);
            float jt = MathF.Min(tl / total, mu * j);
            var t = vt / tl;
            va += t * (jt * invA); vb -= t * (jt * invB);
        }
        if (dynA) rba!.Velocity = va;
        if (dynB) rbb!.Velocity = vb;
    }

    void DispatchEvents()
    {
        foreach (var kv in _cur)
        {
            bool existed = _prev.ContainsKey(kv.Key);
            var p = kv.Value;
            if (p.Trigger) { p.A.RaiseTrigger(existed ? 1 : 0, p.B); p.B.RaiseTrigger(existed ? 1 : 0, p.A); }
            else
            {
                var ca = new Collision3D { Other = p.B, Normal = p.C.Normal, Depth = p.C.Depth, Point = p.C.Point };
                var cb = new Collision3D { Other = p.A, Normal = -p.C.Normal, Depth = p.C.Depth, Point = p.C.Point };
                p.A.RaiseCollision(existed ? 1 : 0, ca); p.B.RaiseCollision(existed ? 1 : 0, cb);
            }
        }
        foreach (var kv in _prev)
        {
            if (_cur.ContainsKey(kv.Key)) continue;
            var p = kv.Value;
            if (p.Trigger) { p.A.RaiseTrigger(2, p.B); p.B.RaiseTrigger(2, p.A); }
            else
            {
                p.A.RaiseCollision(2, new Collision3D { Other = p.B });
                p.B.RaiseCollision(2, new Collision3D { Other = p.A });
            }
        }
    }

    // ------------------------------------------------------------------ queries
    public bool Raycast(in Ray3 ray, float maxDistance, out RaycastHit3D hit, uint layerMask = uint.MaxValue, bool hitTriggers = false)
    {
        hit = default; float best = maxDistance; bool found = false;
        foreach (var c in _colliders)
        {
            if (!c.IsActive || (c.IsTrigger && !hitTriggers) || ((layerMask >> c.Entity.Layer) & 1u) == 0) continue;
            if (!c.WorldBounds.Raycast(ray, out float near, out _) || near > best) continue;
            for (int i = 0; i < c.PartCount; i++)
            {
                if (ShapeRaycast.Raycast(c.GetWorldPart(i), ray, best, out float t, out var n) && t < best)
                {
                    best = t; found = true;
                    hit = new RaycastHit3D { Collider = c, Distance = t, Point = ray.GetPoint(t), Normal = n };
                }
            }
        }
        return found;
    }

    public void Overlap(IConvexShape3D shape, Vector3 position, Quaternion rotation, List<Collider3D> results, uint layerMask = uint.MaxValue)
    {
        var inst = new ShapeInstance3D(shape, position, rotation, 1f);
        var qb = inst.Bounds;
        foreach (var c in _colliders)
        {
            if (!c.IsActive || ((layerMask >> c.Entity.Layer) & 1u) == 0 || !c.WorldBounds.Intersects(qb)) continue;
            for (int i = 0; i < c.PartCount; i++)
                if (_gjk.Intersects(inst, c.GetWorldPart(i))) { results.Add(c); break; }
        }
    }

    public void OverlapSphere(Vector3 center, float radius, List<Collider3D> results, uint layerMask = uint.MaxValue) =>
        Overlap(new SphereShape(radius), center, Quaternion.Identity, results, layerMask);

    public void OverlapBox(Vector3 center, Vector3 halfExtents, Quaternion rotation, List<Collider3D> results, uint layerMask = uint.MaxValue) =>
        Overlap(new BoxShape(halfExtents), center, rotation, results, layerMask);

    internal void QueryBounds(in Bounds3 b, List<Collider3D> results)
    {
        foreach (var c in _colliders) if (c.IsActive && c.WorldBounds.Intersects(b)) results.Add(c);
    }

    internal bool Collide(in ShapeInstance3D a, in ShapeInstance3D b, out Contact3D c) => _gjk.Collide(a, b, out c);
}

/// <summary>Ray vs placed shape: analytic for spheres/boxes, triangle soup for everything else.</summary>
public static class ShapeRaycast
{
    public static bool Raycast(in ShapeInstance3D s, in Ray3 ray, float maxT, out float t, out Vector3 worldNormal)
    {
        t = 0; worldNormal = Vector3.UnitY;
        var inv = Quaternion.Conjugate(s.Rotation);
        float k = s.Scale <= 1e-8f ? 1f : s.Scale;
        var lo = Vector3.Transform(ray.Origin - s.Position, inv) / k;
        var ld = Vector3.Transform(ray.Direction, inv) / k;

        Vector3 ln; bool hit;
        switch (s.Shape)
        {
            case SphereShape sp: hit = Sphere(lo, ld, sp.Radius, out t, out ln); break;
            case BoxShape bx: hit = Box(lo, ld, bx.HalfExtents, out t, out ln); break;
            case ITriangulated tri: hit = Soup(lo, ld, tri.TriangleSoup, out t, out ln); break;
            default: return false;
        }
        if (!hit || t > maxT) return false;
        worldNormal = MathUtil.SafeNormalize(Vector3.Transform(ln, s.Rotation), Vector3.UnitY);
        return true;
    }

    static bool Sphere(Vector3 o, Vector3 d, float r, out float t, out Vector3 n)
    {
        t = 0; n = Vector3.UnitY;
        float a = Vector3.Dot(d, d), b = 2f * Vector3.Dot(o, d), c = Vector3.Dot(o, o) - r * r;
        float disc = b * b - 4f * a * c;
        if (disc < 0f || a < 1e-12f) return false;
        float sq = MathF.Sqrt(disc);
        float t0 = (-b - sq) / (2f * a), t1 = (-b + sq) / (2f * a);
        t = t0 >= 0f ? t0 : t1;
        if (t < 0f) return false;
        n = Vector3.Normalize(o + d * t);
        return true;
    }

    static bool Box(Vector3 o, Vector3 d, Vector3 h, out float t, out Vector3 n)
    {
        t = 0; n = Vector3.UnitY;
        float tNear = float.NegativeInfinity, tFar = float.PositiveInfinity; int axis = 0; float sign = 1f;
        for (int i = 0; i < 3; i++)
        {
            float oo = MathUtil.Axis(o, i), dd = MathUtil.Axis(d, i), hh = MathUtil.Axis(h, i);
            if (MathF.Abs(dd) < 1e-12f) { if (oo < -hh || oo > hh) return false; continue; }
            float t1 = (-hh - oo) / dd, t2 = (hh - oo) / dd; float sgn = -1f;
            if (t1 > t2) { (t1, t2) = (t2, t1); sgn = 1f; }
            if (t1 > tNear) { tNear = t1; axis = i; sign = sgn; }
            if (t2 < tFar) tFar = t2;
            if (tNear > tFar) return false;
        }
        if (tFar < 0f) return false;
        t = tNear >= 0f ? tNear : tFar;
        n = axis == 0 ? new Vector3(sign, 0, 0) : (axis == 1 ? new Vector3(0, sign, 0) : new Vector3(0, 0, sign));
        return true;
    }

    static bool Soup(Vector3 o, Vector3 d, Vector3[] v, out float t, out Vector3 n)
    {
        t = float.PositiveInfinity; n = Vector3.UnitY; bool hit = false;
        for (int i = 0; i + 2 < v.Length; i += 3)
        {
            var e1 = v[i + 1] - v[i]; var e2 = v[i + 2] - v[i];
            var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
            if (MathF.Abs(det) < 1e-12f) continue;
            float inv = 1f / det; var sv = o - v[i];
            float u = Vector3.Dot(sv, p) * inv; if (u < 0f || u > 1f) continue;
            var q = Vector3.Cross(sv, e1); float w = Vector3.Dot(d, q) * inv; if (w < 0f || u + w > 1f) continue;
            float tt = Vector3.Dot(e2, q) * inv;
            if (tt < 0f || tt >= t) continue;
            t = tt; hit = true;
            n = Vector3.Normalize(Vector3.Cross(e1, e2));
            if (Vector3.Dot(n, d) > 0f) n = -n;
        }
        return hit;
    }
}
