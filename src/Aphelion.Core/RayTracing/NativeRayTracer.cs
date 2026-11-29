using System;
using System.Numerics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Aphelion.Mathematics;

namespace Aphelion.RayTracing;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeHit
{
    public float T, U, V;
    public int MeshId, Triangle;
    public float Nx, Ny, Nz;
}

internal static unsafe class NativeMethods
{
    const string Lib = "aphelion_rt";

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ar_version();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr ar_scene_create();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void ar_scene_destroy(IntPtr scene);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void ar_scene_clear(IntPtr scene);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern void ar_scene_build(IntPtr scene);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] public static extern int ar_scene_triangle_count(IntPtr scene);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int ar_scene_add_mesh(IntPtr scene, float* vertices, int vertexCount, int* indices, int indexCount, float* world, int meshId);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int ar_trace(IntPtr scene, float* origin, float* dir, float tMin, float tMax, NativeHit* hit);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int ar_occluded(IntPtr scene, float* origin, float* dir, float tMin, float tMax);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    public static extern int ar_trace_batch(IntPtr scene, float* rays, int rayCount, float tMin, float tMax, NativeHit* hits, int threads);
}

/// <summary>Finds libaphelion_rt next to the app, in $APHELION_NATIVE, or in native/aphelion_rt/build of a source checkout.</summary>
internal static class NativeLoader
{
    static bool _registered;
    public static void Register()
    {
        if (_registered) return;
        _registered = true;
        NativeLibrary.SetDllImportResolver(typeof(NativeLoader).Assembly, (name, asm, path) =>
        {
            if (name != "aphelion_rt") return IntPtr.Zero;
            string file = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "aphelion_rt.dll"
                        : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? "libaphelion_rt.dylib" : "libaphelion_rt.so";
            foreach (var dir in Candidates())
            {
                var full = Path.Combine(dir, file);
                if (File.Exists(full) && NativeLibrary.TryLoad(full, out var h)) return h;
            }
            return IntPtr.Zero; // fall back to default probing
        });
    }

    static System.Collections.Generic.IEnumerable<string> Candidates()
    {
        var env = Environment.GetEnvironmentVariable("APHELION_NATIVE");
        if (!string.IsNullOrEmpty(env)) yield return env;
        yield return AppContext.BaseDirectory;
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            yield return Path.Combine(d.FullName, "native", "aphelion_rt", "build");
    }
}

/// <summary>P/Invoke wrapper around the C++ <c>aphelion_rt</c> library (BVH, multi-threaded batches).</summary>
public sealed unsafe class NativeRayTracer : IRayTracer
{
    IntPtr _scene;

    public string Backend => "native (aphelion_rt " + Marshal.PtrToStringAnsi(NativeMethods.ar_version()) + ")";
    public int TriangleCount => NativeMethods.ar_scene_triangle_count(_scene);
    /// <summary>Worker threads for batches. 0 = hardware concurrency.</summary>
    public int Threads { get; set; }

    NativeRayTracer(IntPtr scene) { _scene = scene; }

    public static bool TryCreate(out NativeRayTracer? tracer)
    {
        tracer = null;
        try
        {
            NativeLoader.Register();
            NativeMethods.ar_version();
            var s = NativeMethods.ar_scene_create();
            if (s == IntPtr.Zero) return false;
            tracer = new NativeRayTracer(s);
            return true;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
        catch (BadImageFormatException) { return false; }
    }

    public void Clear() => NativeMethods.ar_scene_clear(_scene);

    public void AddMesh(Vector3[] vertices, int[] indices, in Matrix4x4 world, int meshId)
    {
        if (vertices.Length == 0 || indices.Length < 3) return;
        Matrix4x4 w = world;
        fixed (Vector3* v = vertices)
        fixed (int* i = indices)
        {
            int r = NativeMethods.ar_scene_add_mesh(_scene, (float*)v, vertices.Length, i, indices.Length, (float*)&w, meshId);
            if (r < 0) throw new ArgumentException("Native ray tracer rejected the mesh (invalid indices?).");
        }
    }

    public void Build() => NativeMethods.ar_scene_build(_scene);

    static RayHit Convert(in NativeHit n, in Ray3 ray)
    {
        var h = new RayHit
        {
            T = n.T, U = n.U, V = n.V, MeshId = n.MeshId, Triangle = n.Triangle,
            Normal = new Vector3(n.Nx, n.Ny, n.Nz)
        };
        h.Point = ray.Origin + ray.Direction * n.T;
        return h;
    }

    public bool Raycast(in Ray3 ray, float tMax, out RayHit hit, float tMin = 1e-4f)
    {
        float* o = stackalloc float[3] { ray.Origin.X, ray.Origin.Y, ray.Origin.Z };
        float* d = stackalloc float[3] { ray.Direction.X, ray.Direction.Y, ray.Direction.Z };
        NativeHit nh;
        int r = NativeMethods.ar_trace(_scene, o, d, tMin, tMax, &nh);
        if (r == 0) { hit = new RayHit { MeshId = -1, Triangle = -1 }; return false; }
        hit = Convert(nh, ray);
        return true;
    }

    public bool Occluded(in Ray3 ray, float tMax, float tMin = 1e-4f)
    {
        float* o = stackalloc float[3] { ray.Origin.X, ray.Origin.Y, ray.Origin.Z };
        float* d = stackalloc float[3] { ray.Direction.X, ray.Direction.Y, ray.Direction.Z };
        return NativeMethods.ar_occluded(_scene, o, d, tMin, tMax) != 0;
    }

    public int RaycastBatch(ReadOnlySpan<Ray3> rays, Span<RayHit> hits, float tMax, float tMin = 1e-4f)
    {
        int n = rays.Length;
        if (hits.Length < n) throw new ArgumentException("hits span is shorter than rays.");
        if (n == 0) return 0;
        var flat = new float[n * 6];
        for (int i = 0; i < n; i++)
        {
            var r = rays[i];
            flat[i * 6] = r.Origin.X; flat[i * 6 + 1] = r.Origin.Y; flat[i * 6 + 2] = r.Origin.Z;
            flat[i * 6 + 3] = r.Direction.X; flat[i * 6 + 4] = r.Direction.Y; flat[i * 6 + 5] = r.Direction.Z;
        }
        var native = new NativeHit[n];
        int count;
        fixed (float* f = flat)
        fixed (NativeHit* h = native)
            count = NativeMethods.ar_trace_batch(_scene, f, n, tMin, tMax, h, Threads);
        for (int i = 0; i < n; i++)
            hits[i] = native[i].MeshId >= 0 ? Convert(native[i], rays[i]) : new RayHit { MeshId = -1, Triangle = -1 };
        return count;
    }

    public void Dispose()
    {
        if (_scene != IntPtr.Zero) { NativeMethods.ar_scene_destroy(_scene); _scene = IntPtr.Zero; }
        GC.SuppressFinalize(this);
    }

    ~NativeRayTracer() { if (_scene != IntPtr.Zero) NativeMethods.ar_scene_destroy(_scene); }
}
