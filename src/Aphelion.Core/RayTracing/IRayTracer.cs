using System;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.RayTracing;

public struct RayHit
{
    public float T;
    /// <summary>Barycentric coordinates of vertices 1 and 2 (weight of vertex 0 = 1 - U - V).</summary>
    public float U, V;
    public int MeshId;
    public int Triangle;
    /// <summary>Geometric normal, facing the ray origin.</summary>
    public Vector3 Normal;
    public Vector3 Point;
    public readonly bool IsHit => MeshId >= 0;
}

/// <summary>
/// Ray queries against a static triangle soup. Two implementations ship:
/// <see cref="NativeRayTracer"/> (C++ BVH + threads) and <see cref="ManagedRayTracer"/> (pure C# fallback).
/// </summary>
public interface IRayTracer : IDisposable
{
    string Backend { get; }
    int TriangleCount { get; }
    void Clear();
    void AddMesh(Vector3[] vertices, int[] indices, in Matrix4x4 world, int meshId);
    void Build();
    bool Raycast(in Ray3 ray, float tMax, out RayHit hit, float tMin = 1e-4f);
    bool Occluded(in Ray3 ray, float tMax, float tMin = 1e-4f);
    /// <summary>Returns the number of rays that hit. <paramref name="hits"/> must be at least as long as <paramref name="rays"/>.</summary>
    int RaycastBatch(ReadOnlySpan<Ray3> rays, Span<RayHit> hits, float tMax, float tMin = 1e-4f);
}

public static class RayTracerFactory
{
    /// <summary>Creates the native tracer if libaphelion_rt can be loaded, otherwise the managed one.</summary>
    public static IRayTracer Create(bool preferNative = true)
    {
        if (preferNative && NativeRayTracer.TryCreate(out var native))
            return native!;
        if (preferNative) Log.Warn("Native ray tracer (aphelion_rt) not found; using managed fallback.");
        return new ManagedRayTracer();
    }

    public static void AddMesh(this IRayTracer rt, Mesh mesh, in Matrix4x4 world, int meshId) =>
        rt.AddMesh(mesh.Vertices, mesh.Indices, world, meshId);
}
