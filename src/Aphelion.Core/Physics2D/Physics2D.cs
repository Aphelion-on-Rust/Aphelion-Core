using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Physics;

namespace Aphelion.Physics2D;

public struct Collision2D
{
    public Collider2D Other;
    public Vector2 Normal;
    public float Depth;
    public Vector2 Point;
}

public struct RaycastHit2D
{
    public Collider2D Collider;
    public float Distance;
    public Vector2 Point;
    public Vector2 Normal;
}

public abstract class Collider2D : Component
{
    static int _nextId = 1;
    public int ColliderId { get; } = _nextId++;
    public Vector2 Offset { get; set; }
    public bool IsTrigger { get; set; }
    public PhysicsMaterial Material { get; set; } = PhysicsMaterial.Default;

    public event Action<Collision2D>? CollisionEnter, CollisionStay, CollisionExit;
    public event Action<Collider2D>? TriggerEnter, TriggerStay, TriggerExit;

    public abstract int PartCount { get; }
    public abstract IConvexShape2D GetPart(int i);
    public Rigidbody2D? Body => Entity.GetComponent<Rigidbody2D>();

    int _ver = -1; Bounds2 _bounds;
    protected void InvalidateShape() { _ver = -1; }

    float ZRotation
    {
        get { var q = Transform.WorldRotation; return MathF.Atan2(2f * (q.W * q.Z + q.X * q.Y), 1f - 2f * (q.Y * q.Y + q.Z * q.Z)); }
    }
    /// <summary>When false the entity's scale does not affect the shape (the owner sizes the shape itself).</summary>
    public bool UseTransformScale { get; set; } = true;
    float Scale { get { if (!UseTransformScale) return 1f; var s = Transform.LossyScale; return MathF.Max(MathF.Abs(s.X), MathF.Abs(s.Y)); } }

    public ShapeInstance2D GetWorldPart(int i)
    {
        float rot = ZRotation, sc = Scale;
        var p = Transform.WorldPosition;
        var pos = new Vector2(p.X, p.Y) + MathUtil.Rotate(Offset * sc, rot);
        return new ShapeInstance2D(GetPart(i), pos, rot, sc);
    }

    public Bounds2 WorldBounds
    {
        get
        {
            if (_ver != Transform.Version)
            {
                var b = Bounds2.Empty;
                for (int i = 0; i < PartCount; i++) b.Encapsulate(GetWorldPart(i).Bounds);
                _bounds = b; _ver = Transform.Version;
            }
            return _bounds;
        }
    }

    internal void RaiseCollision(int k, in Collision2D c) { if (k == 0) CollisionEnter?.Invoke(c); else if (k == 1) CollisionStay?.Invoke(c); else CollisionExit?.Invoke(c); }
    internal void RaiseTrigger(int k, Collider2D o) { if (k == 0) TriggerEnter?.Invoke(o); else if (k == 1) TriggerStay?.Invoke(o); else TriggerExit?.Invoke(o); }

    protected internal override void OnAttach() => Scene.GetSystem<PhysicsWorld2D>()?.Register(this);
    protected internal override void OnDestroy() => Scene.GetSystem<PhysicsWorld2D>()?.Unregister(this);
}

public sealed class CircleCollider2D : Collider2D
{
    float _r = 0.5f; CircleShape2D? _s;
    public float Radius { get => _r; set { _r = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape2D GetPart(int i) => _s ??= new CircleShape2D(_r);
}

public sealed class BoxCollider2D : Collider2D
{
    Vector2 _size = Vector2.One; BoxShape2D? _s;
    public Vector2 Size { get => _size; set { _size = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape2D GetPart(int i) => _s ??= new BoxShape2D(_size * 0.5f);
}

public sealed class CapsuleCollider2D : Collider2D
{
    float _r = 0.25f, _h = 1f; CapsuleShape2D? _s;
    public float Radius { get => _r; set { _r = value; _s = null; InvalidateShape(); } }
    /// <summary>Total height including caps.</summary>
    public float Height { get => _h; set { _h = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape2D GetPart(int i) => _s ??= new CapsuleShape2D(_r, MathF.Max(0, _h * 0.5f - _r));
}

public sealed class PolygonCollider2D : Collider2D
{
    PolygonShape2D? _s;
    public void SetPoints(Vector2[] convexPoints) { _s = new PolygonShape2D(convexPoints); InvalidateShape(); }
    public override int PartCount => _s == null ? 0 : 1;
    public override IConvexShape2D GetPart(int i) => _s ?? throw new InvalidOperationException("Call SetPoints first.");
}

/// <summary>Open polyline made of segments (walls / tracks). Static use.</summary>
public sealed class EdgeCollider2D : Collider2D
{
    SegmentShape2D[] _segs = Array.Empty<SegmentShape2D>();
    public void SetPoints(params Vector2[] points)
    {
        var l = new List<SegmentShape2D>();
        for (int i = 0; i + 1 < points.Length; i++) l.Add(new SegmentShape2D(points[i], points[i + 1]));
        _segs = l.ToArray(); InvalidateShape();
    }
    public override int PartCount => _segs.Length;
    public override IConvexShape2D GetPart(int i) => _segs[i];
}

/// <summary>Merges several convex polygons into one collider (concave shapes, merged tilemap chunks).</summary>
public sealed class CompositeCollider2D : Collider2D
{
    readonly List<IConvexShape2D> _parts = new();
    public void Clear() { _parts.Clear(); InvalidateShape(); }
    public void AddPolygon(Vector2[] convex) { _parts.Add(new PolygonShape2D(convex)); InvalidateShape(); }
    public void AddBox(Vector2 center, Vector2 size)
    {
        var h = size * 0.5f;
        AddPolygon(new[] { center + new Vector2(-h.X, -h.Y), center + new Vector2(h.X, -h.Y), center + new Vector2(h.X, h.Y), center + new Vector2(-h.X, h.Y) });
    }
    public override int PartCount => _parts.Count;
    public override IConvexShape2D GetPart(int i) => _parts[i];
}

public sealed class Rigidbody2D : Component
{
    Vector2 _force; Vector2 _prev; bool _hasPrev; float _torque;
    public float Mass { get; set; } = 1f;
    public float GravityScale { get; set; } = 1f;
    public bool IsKinematic { get; set; }
    public float Drag { get; set; }
    public float AngularDrag { get; set; } = 0.05f;
    public Vector2 Velocity { get; set; }
    /// <summary>Extra constant acceleration for this body only (on top of world gravity x <see cref="GravityScale"/>).</summary>
    public Vector2 ExtraGravity { get; set; }
    /// <summary>Rotation speed about Z (rad/s).</summary>
    public float AngularVelocity { get; set; }
    /// <summary>When true (default) contacts never rotate the body: ideal for characters. Set false for tumbling crates, wheels, pendulums.</summary>
    public bool FreezeRotation { get; set; } = true;
    /// <summary>Moment of inertia. 0 = estimate from the collider's bounds.</summary>
    public float Inertia { get; set; }
    public float InverseMass => IsKinematic || Mass <= 0f ? 0f : 1f / Mass;

    public Vector2 Position { get { var p = Transform.WorldPosition; return new Vector2(p.X, p.Y); } }
    /// <summary>Z rotation in radians.</summary>
    public float Rotation { get { var q = Transform.WorldRotation; return MathF.Atan2(2f * (q.W * q.Z + q.X * q.Y), 1f - 2f * (q.Y * q.Y + q.Z * q.Z)); } }

    public float InverseInertia
    {
        get
        {
            if (FreezeRotation || IsKinematic || Mass <= 0f) return 0f;
            if (Inertia > 0f) return 1f / Inertia;
            var col = Entity.GetComponent<Collider2D>();
            if (col == null) return 1f / (Mass * 0.1f);
            var size = col.WorldBounds.Size;
            float i = Mass * (size.X * size.X + size.Y * size.Y) / 12f;
            return i > 1e-6f ? 1f / i : 0f;
        }
    }

    public void AddForce(Vector2 f, ForceMode mode = ForceMode.Force)
    {
        if (IsKinematic) return;
        switch (mode)
        {
            case ForceMode.Force: _force += f; break;
            case ForceMode.Acceleration: _force += f * Mass; break;
            case ForceMode.Impulse: Velocity += f * InverseMass; break;
            case ForceMode.VelocityChange: Velocity += f; break;
        }
    }

    public void AddTorque(float torque) { _torque += torque; }

    internal void Integrate(float dt, Vector2 gravity)
    {
        var p3 = Transform.WorldPosition; var pos = new Vector2(p3.X, p3.Y);
        if (IsKinematic)
        {
            Velocity = _hasPrev && dt > 0 ? (pos - _prev) / dt : Vector2.Zero;
            _prev = pos; _hasPrev = true; return;
        }
        Velocity += (gravity * GravityScale + ExtraGravity) * dt + _force * InverseMass * dt;
        _force = Vector2.Zero;
        Velocity *= 1f / (1f + Drag * dt);
        pos += Velocity * dt;
        Transform.WorldPosition = new Vector3(pos.X, pos.Y, p3.Z);

        float invI = InverseInertia;
        if (invI > 0f) { AngularVelocity += _torque * invI * dt; AngularVelocity *= 1f / (1f + AngularDrag * dt); }
        else AngularVelocity = 0f;
        _torque = 0f;
        if (MathF.Abs(AngularVelocity) > 1e-6f)
            Transform.WorldRotation = Quaternion.Normalize(Quaternion.Concatenate(Transform.WorldRotation, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, AngularVelocity * dt)));
        _prev = pos; _hasPrev = true;
    }

    protected internal override void OnAttach() => Scene.GetSystem<PhysicsWorld2D>()?.Register(this);
    protected internal override void OnDestroy() => Scene.GetSystem<PhysicsWorld2D>()?.Unregister(this);
}

/// <summary>How <see cref="PhysicsWorld2D.PairRule"/> classifies a pair of colliders.</summary>
public enum PairMode { Default, Ignore, Overlap }

public sealed class PhysicsWorld2D : ISceneSystem
{
    sealed class Pair { public Collider2D A = null!, B = null!; public Contact2D C; public bool Trigger; }

    readonly List<Collider2D> _colliders = new();
    readonly List<Rigidbody2D> _bodies = new();
    readonly List<Joint2D> _joints = new();
    readonly GjkEpa2D _gjk = new();
    readonly uint[] _matrix = new uint[32];
    Dictionary<long, Pair> _prev = new(), _cur = new();

    public int Order => 1;
    /// <summary>Default is zero gravity (top-down / isometric). Set (0,-9.81) for platformers.</summary>
    public Vector2 Gravity { get; set; } = Vector2.Zero;
    public int SolverIterations { get; set; } = 4;
    /// <summary>When true the world does not step (bodies freeze, no collision events).</summary>
    public bool Paused { get; set; }
    /// <summary>Optional filter: decide per pair whether to collide normally, ignore, or only report overlaps (no resolution).</summary>
    public Func<Collider2D, Collider2D, PairMode>? PairRule { get; set; }

    public PhysicsWorld2D() { Array.Fill(_matrix, uint.MaxValue); }
    public void Initialize(Scene scene) { }
    public void Shutdown() { _colliders.Clear(); _bodies.Clear(); }
    public void Update(float dt) { }

    internal void Register(Collider2D c) { if (!_colliders.Contains(c)) _colliders.Add(c); }
    internal void Unregister(Collider2D c) => _colliders.Remove(c);
    internal void Register(Joint2D j) { if (!_joints.Contains(j)) _joints.Add(j); }
    internal void Unregister(Joint2D j) => _joints.Remove(j);
    internal void Register(Rigidbody2D r) { if (!_bodies.Contains(r)) _bodies.Add(r); }
    internal void Unregister(Rigidbody2D r) => _bodies.Remove(r);

    public void SetLayerCollision(int a, int b, bool collide)
    {
        if (collide) { _matrix[a] |= 1u << b; _matrix[b] |= 1u << a; } else { _matrix[a] &= ~(1u << b); _matrix[b] &= ~(1u << a); }
    }
    public bool GetLayerCollision(int a, int b) => ((_matrix[a] >> b) & 1u) != 0;

    public void FixedUpdate(float dt)
    {
        if (Paused) return;
        foreach (var rb in _bodies) if (rb.IsActive) rb.Integrate(dt, Gravity);
        _cur.Clear();
        int iterations = Math.Max(1, SolverIterations);
        for (int it = 0; it < iterations; it++)
        {
            DetectAndResolve(it == 0);
            foreach (var j in _joints) if (j.IsActive) j.Solve(dt, it);
        }
        Dispatch();
        (_prev, _cur) = (_cur, _prev);
    }

    bool Narrow(Collider2D a, Collider2D b, out Contact2D best)
    {
        best = default; bool found = false;
        for (int i = 0; i < a.PartCount; i++)
        {
            var ia = a.GetWorldPart(i);
            for (int j = 0; j < b.PartCount; j++)
                if (_gjk.Collide(ia, b.GetWorldPart(j), out var c) && (!found || c.Depth > best.Depth)) { best = c; found = true; }
        }
        return found;
    }

    void DetectAndResolve(bool first)
    {
        for (int i = 0; i < _colliders.Count; i++)
        {
            var a = _colliders[i]; if (!a.IsActive) continue;
            var rba = a.Body;
            for (int j = i + 1; j < _colliders.Count; j++)
            {
                var b = _colliders[j]; if (!b.IsActive || a.Entity == b.Entity) continue;
                var rbb = b.Body;
                if (rba == null && rbb == null) continue;
                var mode = PairRule != null ? PairRule(a, b) : PairMode.Default;
                if (mode == PairMode.Ignore) continue;
                bool trig = a.IsTrigger || b.IsTrigger || mode == PairMode.Overlap;
                bool dynA = rba != null && !rba.IsKinematic, dynB = rbb != null && !rbb.IsKinematic;
                if (!trig && !dynA && !dynB) continue;
                if (!GetLayerCollision(a.Entity.Layer, b.Entity.Layer)) continue;
                if (!a.WorldBounds.Intersects(b.WorldBounds) || !Narrow(a, b, out var c)) continue;
                if (first)
                {
                    long key = ((long)Math.Min(a.ColliderId, b.ColliderId) << 32) | (uint)Math.Max(a.ColliderId, b.ColliderId);
                    _cur[key] = new Pair { A = a, B = b, C = c, Trigger = trig };
                }
                if (!trig) Resolve(a, b, rba, rbb, dynA, dynB, c);
            }
        }
    }

    static Vector2 Cross(float w, Vector2 r) => new(-w * r.Y, w * r.X);
    static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    static void Resolve(Collider2D a, Collider2D b, Rigidbody2D? rba, Rigidbody2D? rbb, bool dynA, bool dynB, in Contact2D c)
    {
        float invA = dynA ? rba!.InverseMass : 0f, invB = dynB ? rbb!.InverseMass : 0f, total = invA + invB;
        if (total <= 0f) return;
        float invIA = dynA ? rba!.InverseInertia : 0f, invIB = dynB ? rbb!.InverseInertia : 0f;
        var n = c.Normal;

        // positional correction
        float corr = MathF.Max(c.Depth - 0.005f, 0f) / total * 0.8f;
        if (dynA) { var p = a.Transform.WorldPosition; a.Transform.WorldPosition = new Vector3(p.X - n.X * corr * invA, p.Y - n.Y * corr * invA, p.Z); }
        if (dynB) { var p = b.Transform.WorldPosition; b.Transform.WorldPosition = new Vector3(p.X + n.X * corr * invB, p.Y + n.Y * corr * invB, p.Z); }

        // lever arms from each body's center (use the body position, falling back to collider center)
        var comA = rba != null ? rba.Position : a.WorldBounds.Center;
        var comB = rbb != null ? rbb.Position : b.WorldBounds.Center;
        var rA = c.Point - comA; var rB = c.Point - comB;

        var va = rba?.Velocity ?? Vector2.Zero; var vb = rbb?.Velocity ?? Vector2.Zero;
        float wa = rba?.AngularVelocity ?? 0f, wb = rbb?.AngularVelocity ?? 0f;

        var rv = (vb + Cross(wb, rB)) - (va + Cross(wa, rA));
        float vn = Vector2.Dot(rv, n);
        if (vn >= 0f) return;

        float raN = Cross(rA, n), rbN = Cross(rB, n);
        float k = total + invIA * raN * raN + invIB * rbN * rbN;
        float e = PhysicsMaterial.CombineRestitution(a.Material, b.Material);
        if (-vn < 0.5f) e = 0f;
        float j = -(1f + e) * vn / k;
        var P = n * j;
        va -= P * invA; wa -= invIA * Cross(rA, P);
        vb += P * invB; wb += invIB * Cross(rB, P);

        // Coulomb friction
        rv = (vb + Cross(wb, rB)) - (va + Cross(wa, rA));
        var vt = rv - n * Vector2.Dot(rv, n); float tl = vt.Length();
        if (tl > 1e-6f)
        {
            var t = vt / tl;
            float raT = Cross(rA, t), rbT = Cross(rB, t);
            float kt = total + invIA * raT * raT + invIB * rbT * rbT;
            float jt = MathF.Min(tl / kt, PhysicsMaterial.CombineFriction(a.Material, b.Material) * j);
            var Pt = -t * jt;
            va -= Pt * invA; wa -= invIA * Cross(rA, Pt);
            vb += Pt * invB; wb += invIB * Cross(rB, Pt);
        }
        if (dynA) { rba!.Velocity = va; rba.AngularVelocity = wa; }
        if (dynB) { rbb!.Velocity = vb; rbb.AngularVelocity = wb; }
    }

    void Dispatch()
    {
        foreach (var kv in _cur)
        {
            int k = _prev.ContainsKey(kv.Key) ? 1 : 0; var p = kv.Value;
            if (p.Trigger) { p.A.RaiseTrigger(k, p.B); p.B.RaiseTrigger(k, p.A); }
            else
            {
                p.A.RaiseCollision(k, new Collision2D { Other = p.B, Normal = p.C.Normal, Depth = p.C.Depth, Point = p.C.Point });
                p.B.RaiseCollision(k, new Collision2D { Other = p.A, Normal = -p.C.Normal, Depth = p.C.Depth, Point = p.C.Point });
            }
        }
        foreach (var kv in _prev)
        {
            if (_cur.ContainsKey(kv.Key)) continue;
            var p = kv.Value;
            if (p.Trigger) { p.A.RaiseTrigger(2, p.B); p.B.RaiseTrigger(2, p.A); }
            else { p.A.RaiseCollision(2, new Collision2D { Other = p.B }); p.B.RaiseCollision(2, new Collision2D { Other = p.A }); }
        }
    }

    // ------------------------------------------------------------ queries
    public void OverlapPoint(Vector2 point, List<Collider2D> results, uint layerMask = uint.MaxValue) =>
        Overlap(new CircleShape2D(0.0005f), point, 0f, results, layerMask);

    public void OverlapCircle(Vector2 center, float radius, List<Collider2D> results, uint layerMask = uint.MaxValue) =>
        Overlap(new CircleShape2D(radius), center, 0f, results, layerMask);

    public void OverlapBox(Vector2 center, Vector2 size, float angleRad, List<Collider2D> results, uint layerMask = uint.MaxValue) =>
        Overlap(new BoxShape2D(size * 0.5f), center, angleRad, results, layerMask);

    public void Overlap(IConvexShape2D shape, Vector2 pos, float rot, List<Collider2D> results, uint layerMask = uint.MaxValue)
    {
        var inst = new ShapeInstance2D(shape, pos, rot, 1f); var qb = inst.Bounds;
        foreach (var c in _colliders)
        {
            if (!c.IsActive || ((layerMask >> c.Entity.Layer) & 1u) == 0 || !c.WorldBounds.Intersects(qb)) continue;
            for (int i = 0; i < c.PartCount; i++) if (_gjk.Intersects(inst, c.GetWorldPart(i))) { results.Add(c); break; }
        }
    }

    internal void QueryBounds(in Bounds2 b, List<Collider2D> results)
    {
        foreach (var c in _colliders) if (c.IsActive && c.WorldBounds.Intersects(b)) results.Add(c);
    }
    internal bool Collide(in ShapeInstance2D a, in ShapeInstance2D b, out Contact2D c) => _gjk.Collide(a, b, out c);

    /// <summary>Ray against colliders: circles are analytic, other shapes are tested against their support-point polygon outline (sampled).</summary>
    public bool Raycast(Vector2 origin, Vector2 direction, float maxDistance, out RaycastHit2D hit, uint layerMask = uint.MaxValue, bool hitTriggers = false)
    {
        hit = default; float best = maxDistance; bool found = false;
        var d = MathUtil.SafeNormalize(direction, Vector2.UnitX);
        foreach (var c in _colliders)
        {
            if (!c.IsActive || (c.IsTrigger && !hitTriggers) || ((layerMask >> c.Entity.Layer) & 1u) == 0) continue;
            for (int i = 0; i < c.PartCount; i++)
            {
                if (RayShape(c.GetWorldPart(i), origin, d, best, out float t, out var n) && t < best)
                { best = t; found = true; hit = new RaycastHit2D { Collider = c, Distance = t, Point = origin + d * t, Normal = n }; }
            }
        }
        return found;
    }

    static bool RayShape(in ShapeInstance2D s, Vector2 o, Vector2 d, float maxT, out float t, out Vector2 n)
    {
        t = 0; n = Vector2.UnitY;
        if (s.Shape is CircleShape2D circle)
        {
            var m = o - s.Position; float r = circle.Radius * s.Scale;
            float b = Vector2.Dot(m, d), c = Vector2.Dot(m, m) - r * r;
            float disc = b * b - c; if (disc < 0f) return false;
            float sq = MathF.Sqrt(disc); t = -b - sq; if (t < 0f) t = -b + sq;
            if (t < 0f || t > maxT) return false;
            n = MathUtil.SafeNormalize(o + d * t - s.Position, Vector2.UnitY); return true;
        }
        // Outline by sampling the support function (exact for polygons/boxes, approximate for capsules).
        const int N = 48; Vector2 prev = Vector2.Zero; bool havePrev = false, hit = false; float bestT = maxT; Vector2 bestN = n;
        Vector2 first = Vector2.Zero;
        for (int k = 0; k <= N; k++)
        {
            float a = MathUtil.Pi * 2f * k / N;
            var p = s.Support(new Vector2(MathF.Cos(a), MathF.Sin(a)));
            if (k == 0) first = p;
            if (k == N) p = first;
            if (havePrev && (p - prev).LengthSquared() > 1e-12f)
            {
                var e = p - prev; var q = prev - o; float den = MathUtil.Cross(d, e);
                if (MathF.Abs(den) > 1e-9f)
                {
                    float tt = MathUtil.Cross(q, e) / den, u = MathUtil.Cross(q, d) / den;
                    if (tt >= 0f && tt < bestT && u >= 0f && u <= 1f)
                    {
                        bestT = tt; hit = true;
                        var nn = MathUtil.SafeNormalize(MathUtil.Perp(e), Vector2.UnitY);
                        bestN = Vector2.Dot(nn, d) > 0 ? -nn : nn;
                    }
                }
            }
            prev = p; havePrev = true;
        }
        t = bestT; n = bestN; return hit;
    }
}

/// <summary>Kinematic circle/capsule mover for top-down and isometric characters (collide-and-depenetrate).</summary>
public sealed class CharacterController2D : Component
{
    readonly List<Collider2D> _hits = new();
    public float Radius { get; set; } = 0.3f;
    public Vector2 Offset { get; set; }
    public bool Collided { get; private set; }

    public void Move(Vector2 motion)
    {
        var world = Scene.GetSystem<PhysicsWorld2D>();
        var p3 = Transform.WorldPosition; var pos = new Vector2(p3.X, p3.Y) + Offset;
        Collided = false;
        if (world == null) { Transform.WorldPosition = p3 + new Vector3(motion, 0); return; }

        var shape = new CircleShape2D(Radius);
        int steps = Math.Max(1, (int)MathF.Ceiling(motion.Length() / MathF.Max(Radius * 0.5f, 0.02f)));
        var step = motion / steps;
        for (int s = 0; s < steps; s++)
        {
            pos += step;
            for (int iter = 0; iter < 4; iter++)
            {
                var me = new ShapeInstance2D(shape, pos, 0f, 1f);
                _hits.Clear(); world.QueryBounds(me.Bounds, _hits);
                bool any = false;
                foreach (var c in _hits)
                {
                    if (c.Entity == Entity || c.IsTrigger) continue;
                    for (int i = 0; i < c.PartCount; i++)
                        if (world.Collide(me, c.GetWorldPart(i), out var ct)) { pos -= ct.Normal * ct.Depth; any = true; Collided = true; me = new ShapeInstance2D(shape, pos, 0f, 1f); }
                }
                if (!any) break;
            }
        }
        Transform.WorldPosition = new Vector3(pos.X - Offset.X, pos.Y - Offset.Y, p3.Z);
    }
}
