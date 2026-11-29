using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>Indexed triangle mesh (CCW winding = front face).</summary>
public sealed class Mesh
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; } = "Mesh";
    public Vector3[] Vertices { get; set; } = Array.Empty<Vector3>();
    public Vector3[] Normals { get; set; } = Array.Empty<Vector3>();
    public Vector2[] UVs { get; set; } = Array.Empty<Vector2>();
    /// <summary>Optional per-vertex color. The light baker writes baked lighting here.</summary>
    public Color[]? Colors { get; set; }
    public int[] Indices { get; set; } = Array.Empty<int>();
    public Bounds3 Bounds { get; private set; } = Bounds3.Empty;
    public int TriangleCount => Indices.Length / 3;

    /// <summary>Incremented when vertex data changes so GPU backends re-upload. Call <see cref="MarkDirty"/> after editing arrays in place.</summary>
    public int Revision { get; private set; }
    public void MarkDirty() => Revision++;

    public void RecalculateBounds()
    {
        var b = Bounds3.Empty;
        foreach (var v in Vertices) b.Encapsulate(v);
        Bounds = b; Revision++;
    }

    public void RecalculateNormals()
    {
        var n = new Vector3[Vertices.Length];
        for (int i = 0; i + 2 < Indices.Length; i += 3)
        {
            Vector3 a = Vertices[Indices[i]], b = Vertices[Indices[i + 1]], c = Vertices[Indices[i + 2]];
            var fn = Vector3.Cross(b - a, c - a); // area-weighted
            n[Indices[i]] += fn; n[Indices[i + 1]] += fn; n[Indices[i + 2]] += fn;
        }
        for (int i = 0; i < n.Length; i++) n[i] = MathUtil.SafeNormalize(n[i], Vector3.UnitY);
        Normals = n; Revision++;
    }

    // ------------------------------------------------------------------ primitives

    /// <summary>Quad in the XY plane facing +Z, centered on the origin.</summary>
    public static Mesh CreateQuad(float width = 1f, float height = 1f)
    {
        float hw = width / 2, hh = height / 2;
        var m = new Mesh
        {
            Name = "Quad",
            Vertices = new[] { new Vector3(-hw, -hh, 0), new Vector3(hw, -hh, 0), new Vector3(hw, hh, 0), new Vector3(-hw, hh, 0) },
            Normals = new[] { Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ },
            UVs = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) },
            Indices = new[] { 0, 1, 2, 0, 2, 3 }
        };
        m.RecalculateBounds();
        return m;
    }

    /// <summary>Subdivided plane in the XZ plane facing +Y.</summary>
    public static Mesh CreatePlane(float width = 10f, float depth = 10f, int xSegments = 1, int zSegments = 1)
    {
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        for (int z = 0; z <= zSegments; z++)
            for (int x = 0; x <= xSegments; x++)
            {
                float u = (float)x / xSegments, v = (float)z / zSegments;
                verts.Add(new Vector3((u - 0.5f) * width, 0, (v - 0.5f) * depth));
                uvs.Add(new Vector2(u, v));
            }
        for (int z = 0; z < zSegments; z++)
            for (int x = 0; x < xSegments; x++)
            {
                int a = z * (xSegments + 1) + x, b = a + 1, c = a + xSegments + 1, d = c + 1;
                idx.AddRange(new[] { a, c, b, b, c, d });
            }
        var m = new Mesh { Name = "Plane", Vertices = verts.ToArray(), UVs = uvs.ToArray(), Indices = idx.ToArray() };
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    public static Mesh CreateCube(float size = 1f)
    {
        float h = size / 2;
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        void Face(Vector3 n, Vector3 u, Vector3 v)
        {
            int b = verts.Count;
            verts.Add((n - u - v) * h); verts.Add((n + u - v) * h); verts.Add((n + u + v) * h); verts.Add((n - u + v) * h);
            for (int i = 0; i < 4; i++) norms.Add(n);
            uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(0, 0));
            idx.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        Face(Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY);
        Face(-Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitY);
        Face(Vector3.UnitX, -Vector3.UnitZ, Vector3.UnitY);
        Face(-Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY);
        Face(Vector3.UnitY, Vector3.UnitX, -Vector3.UnitZ);
        Face(-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ);
        var m = new Mesh { Name = "Cube", Vertices = verts.ToArray(), Normals = norms.ToArray(), UVs = uvs.ToArray(), Indices = idx.ToArray() };
        m.RecalculateBounds();
        return m;
    }

    public static Mesh CreateSphere(float radius = 0.5f, int segments = 24, int rings = 16)
    {
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        for (int i = 0; i <= rings; i++)
        {
            float phi = MathF.PI * i / rings;
            float y = MathF.Cos(phi), rr = MathF.Sin(phi);
            for (int j = 0; j <= segments; j++)
            {
                float th = 2 * MathF.PI * j / segments;
                var n = new Vector3(rr * MathF.Cos(th), y, rr * MathF.Sin(th));
                verts.Add(n * radius); norms.Add(n); uvs.Add(new Vector2((float)j / segments, (float)i / rings));
            }
        }
        for (int i = 0; i < rings; i++)
            for (int j = 0; j < segments; j++)
            {
                int a = i * (segments + 1) + j, b = a + segments + 1;
                idx.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
            }
        var m = new Mesh { Name = "Sphere", Vertices = verts.ToArray(), Normals = norms.ToArray(), UVs = uvs.ToArray(), Indices = idx.ToArray() };
        m.RecalculateBounds();
        return m;
    }

    public static Mesh CreateCylinder(float radius = 0.5f, float height = 1f, int segments = 24)
    {
        var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        float hh = height / 2;
        for (int j = 0; j <= segments; j++)
        {
            float th = 2 * MathF.PI * j / segments;
            var n = new Vector3(MathF.Cos(th), 0, MathF.Sin(th));
            verts.Add(new Vector3(n.X * radius, -hh, n.Z * radius)); norms.Add(n); uvs.Add(new Vector2((float)j / segments, 1));
            verts.Add(new Vector3(n.X * radius, hh, n.Z * radius)); norms.Add(n); uvs.Add(new Vector2((float)j / segments, 0));
        }
        for (int j = 0; j < segments; j++)
        {
            int a = j * 2;
            idx.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
        }
        for (int cap = 0; cap < 2; cap++)
        {
            float y = cap == 0 ? -hh : hh; var n = cap == 0 ? -Vector3.UnitY : Vector3.UnitY;
            int center = verts.Count;
            verts.Add(new Vector3(0, y, 0)); norms.Add(n); uvs.Add(new Vector2(0.5f, 0.5f));
            for (int j = 0; j <= segments; j++)
            {
                float th = 2 * MathF.PI * j / segments;
                verts.Add(new Vector3(MathF.Cos(th) * radius, y, MathF.Sin(th) * radius)); norms.Add(n);
                uvs.Add(new Vector2(0.5f + 0.5f * MathF.Cos(th), 0.5f + 0.5f * MathF.Sin(th)));
            }
            for (int j = 0; j < segments; j++)
            {
                if (cap == 0) idx.AddRange(new[] { center, center + 1 + j, center + 2 + j });
                else idx.AddRange(new[] { center, center + 2 + j, center + 1 + j });
            }
        }
        var m = new Mesh { Name = "Cylinder", Vertices = verts.ToArray(), Normals = norms.ToArray(), UVs = uvs.ToArray(), Indices = idx.ToArray() };
        m.RecalculateBounds();
        return m;
    }
}
