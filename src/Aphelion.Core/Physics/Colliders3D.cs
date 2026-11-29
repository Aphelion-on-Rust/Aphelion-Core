using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Physics;

public struct Collision3D
{
    public Collider3D Other;
    /// <summary>Normal pointing from this collider toward <see cref="Other"/>.</summary>
    public Vector3 Normal;
    public float Depth;
    public Vector3 Point;
}

public abstract class Collider3D : Component
{
    static int _nextId = 1;
    public int ColliderId { get; } = _nextId++;

    public Vector3 Center { get; set; } = Vector3.Zero;
    public bool IsTrigger { get; set; }
    public PhysicsMaterial Material { get; set; } = PhysicsMaterial.Default;

    public event Action<Collision3D>? CollisionEnter, CollisionStay, CollisionExit;
    public event Action<Collider3D>? TriggerEnter, TriggerStay, TriggerExit;

    public abstract int PartCount { get; }
    public abstract IConvexShape3D GetPart(int index);

    public Rigidbody3D? Body => Entity.GetComponent<Rigidbody3D>();

    int _boundsVersion = -1;
    Bounds3 _bounds;

    float UniformScale
    {
        get { var s = Transform.LossyScale; return MathF.Max(MathF.Abs(s.X), MathF.Max(MathF.Abs(s.Y), MathF.Abs(s.Z))); }
    }

    public ShapeInstance3D GetWorldPart(int i)
    {
        float s = UniformScale;
        var rot = Transform.WorldRotation;
        var pos = Transform.WorldPosition + Vector3.Transform(Center * s, rot);
        return new ShapeInstance3D(GetPart(i), pos, rot, s);
    }

    public Bounds3 WorldBounds
    {
        get
        {
            if (_boundsVersion != Transform.Version)
            {
                var b = Bounds3.Empty;
                for (int i = 0; i < PartCount; i++) b.Encapsulate(GetWorldPart(i).Bounds);
                _bounds = b; _boundsVersion = Transform.Version;
            }
            return _bounds;
        }
    }

    protected void InvalidateShape() { _boundsVersion = -1; }

    internal void RaiseCollision(int kind, in Collision3D c)
    {
        if (kind == 0) CollisionEnter?.Invoke(c); else if (kind == 1) CollisionStay?.Invoke(c); else CollisionExit?.Invoke(c);
    }
    internal void RaiseTrigger(int kind, Collider3D other)
    {
        if (kind == 0) TriggerEnter?.Invoke(other); else if (kind == 1) TriggerStay?.Invoke(other); else TriggerExit?.Invoke(other);
    }

    protected internal override void OnAttach() => Scene.GetSystem<PhysicsWorld3D>()?.Register(this);
    protected internal override void OnDestroy() => Scene.GetSystem<PhysicsWorld3D>()?.Unregister(this);
}

public sealed class SphereCollider : Collider3D
{
    float _r = 0.5f; SphereShape? _s;
    public float Radius { get => _r; set { _r = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape3D GetPart(int i) => _s ??= new SphereShape(_r);
}

public sealed class BoxCollider : Collider3D
{
    Vector3 _size = Vector3.One; BoxShape? _s;
    /// <summary>Full size (not half extents).</summary>
    public Vector3 Size { get => _size; set { _size = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape3D GetPart(int i) => _s ??= new BoxShape(_size * 0.5f);
}

public sealed class CapsuleCollider : Collider3D
{
    float _r = 0.5f, _h = 2f; CapsuleShape? _s;
    public float Radius { get => _r; set { _r = value; _s = null; InvalidateShape(); } }
    /// <summary>Total height including the caps (min 2*Radius).</summary>
    public float Height { get => _h; set { _h = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape3D GetPart(int i) => _s ??= new CapsuleShape(_r, MathF.Max(0f, _h * 0.5f - _r));
}

public sealed class CylinderCollider : Collider3D
{
    float _r = 0.5f, _h = 1f; CylinderShape? _s;
    public float Radius { get => _r; set { _r = value; _s = null; InvalidateShape(); } }
    public float Height { get => _h; set { _h = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape3D GetPart(int i) => _s ??= new CylinderShape(_r, _h * 0.5f);
}

public sealed class ConeCollider : Collider3D
{
    float _r = 0.5f, _h = 1f; ConeShape? _s;
    public float Radius { get => _r; set { _r = value; _s = null; InvalidateShape(); } }
    public float Height { get => _h; set { _h = value; _s = null; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape3D GetPart(int i) => _s ??= new ConeShape(_r, _h * 0.5f);
}

public sealed class PrismCollider : Collider3D
{
    PrismShape _s = PrismShape.Regular(3, 0.5f, 0.5f);
    /// <summary>Set to <see cref="PrismShape.Regular"/> (triangle, hexagon, ...) or any convex polygon prism.</summary>
    public PrismShape Shape { get => _s; set { _s = value; InvalidateShape(); } }
    public override int PartCount => 1;
    public override IConvexShape3D GetPart(int i) => _s;
}

public sealed class ConvexHullCollider : Collider3D
{
    ConvexHullShape? _s;
    public void SetPoints(Vector3[] points) { _s = new ConvexHullShape(points); InvalidateShape(); }
    public override int PartCount => _s == null ? 0 : 1;
    public override IConvexShape3D GetPart(int i) => _s ?? throw new InvalidOperationException("Call SetPoints first.");
}

/// <summary>Collider made of many triangles. Intended for STATIC level geometry (no BVH yet: keep to a few thousand triangles).</summary>
public class TriangleSoupCollider : Collider3D
{
    TriangleShape[] _tris = Array.Empty<TriangleShape>();
    public override int PartCount => _tris.Length;
    public override IConvexShape3D GetPart(int i) => _tris[i];

    protected void SetSoup(Vector3[] vertices, int[] indices)
    {
        var list = new List<TriangleShape>(indices.Length / 3);
        for (int i = 0; i + 2 < indices.Length; i += 3)
            list.Add(new TriangleShape(vertices[indices[i]], vertices[indices[i + 1]], vertices[indices[i + 2]]));
        _tris = list.ToArray();
        InvalidateShape();
    }
}

public sealed class MeshCollider : TriangleSoupCollider
{
    public void SetMesh(Aphelion.Rendering.Mesh mesh) => SetSoup(mesh.Vertices, mesh.Indices);
    public void SetTriangles(Vector3[] vertices, int[] indices) => SetSoup(vertices, indices);
}

/// <summary>Heightfield collider (generated as a triangle grid). Heights are indexed [x, z].</summary>
public sealed class TerrainCollider : TriangleSoupCollider
{
    public void SetHeights(float[,] heights, float cellSize, float heightScale = 1f)
    {
        int nx = heights.GetLength(0), nz = heights.GetLength(1);
        var v = new Vector3[nx * nz]; var idx = new List<int>();
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
                v[z * nx + x] = new Vector3(x * cellSize, heights[x, z] * heightScale, z * cellSize);
        for (int z = 0; z + 1 < nz; z++)
            for (int x = 0; x + 1 < nx; x++)
            {
                int a = z * nx + x, b = a + 1, c = a + nx, d = c + 1;
                idx.AddRange(new[] { a, c, b, b, c, d });
            }
        SetSoup(v, idx.ToArray());
    }
}
