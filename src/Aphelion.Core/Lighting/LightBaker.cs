using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.RayTracing;
using Aphelion.Rendering;

namespace Aphelion.Lighting;

public sealed class BakeSettings
{
    /// <summary>Rays per probe / reflection texel batch (probes) and per vertex (vertex bake uses <see cref="VertexSamples"/>).</summary>
    public int ProbeSamples { get; set; } = 512;
    public int VertexSamples { get; set; } = 64;
    /// <summary>Extra diffuse bounces after the first hit (0 = direct light only at hit points).</summary>
    public int Bounces { get; set; } = 1;
    public Color SkyColor { get; set; } = new(0.45f, 0.62f, 0.9f, 1f);
    public float SkyIntensity { get; set; } = 1f;
    /// <summary>Realtime lights are skipped by default (they are evaluated live).</summary>
    public bool IncludeRealtimeLights { get; set; }
    public bool StaticOnly { get; set; } = true;
    public float MaxDistance { get; set; } = 1000f;
    public int Seed { get; set; } = 1234;
    public bool PreferNative { get; set; } = true;
}

/// <summary>Ray-traced snapshot of the scene's static meshes + lights used for baking.</summary>
public sealed class BakeScene : IDisposable
{
    public IRayTracer Tracer { get; }
    public List<Vector3> Albedo { get; } = new();
    public List<Light> Lights { get; } = new();
    public BakeSettings Settings { get; }

    public BakeScene(Scene scene, BakeSettings settings)
    {
        Settings = settings;
        Tracer = RayTracerFactory.Create(settings.PreferNative);
        int id = 0;
        foreach (var mr in scene.FindComponents<MeshRenderer>())
        {
            if (!mr.Enabled || mr.Mesh == null) continue;
            if (settings.StaticOnly && !mr.IsStatic) continue;
            Tracer.AddMesh(mr.Mesh, mr.Transform.WorldMatrix, id++);
            Albedo.Add((mr.Material?.Color ?? Color.White).ToVector3());
        }
        foreach (var l in scene.FindComponents<Light>())
        {
            if (!l.Enabled) continue;
            if (l.Mode == LightMode.Realtime && !settings.IncludeRealtimeLights) continue;
            Lights.Add(l);
        }
        Tracer.Build();
    }

    public void Dispose() => Tracer.Dispose();
}

/// <summary>
/// CPU light baking through the ray tracer. Unit convention matches the realtime shader:
/// direct = radiance * N·L (no 1/π); indirect = mean cosine-weighted incoming radiance.
/// </summary>
public static class LightBaker
{
    // ------------------------------------------------------------------ public API

    /// <summary>Bakes L2 spherical harmonics into every probe of the group (runs on the calling thread).</summary>
    public static void BakeProbes(Scene scene, LightProbeGroup group, BakeSettings? settings = null)
    {
        settings ??= new BakeSettings();
        using var bs = new BakeScene(scene, settings);
        var rng = new Random(settings.Seed);
        group.Baked.Clear();
        int n = Math.Max(16, settings.ProbeSamples);
        for (int i = 0; i < group.Positions.Count; i++)
        {
            var pos = group.WorldPosition(i);
            var sh = new SphericalHarmonics9();
            for (int s = 0; s < n; s++)
            {
                var dir = UniformSphere(rng);
                var li = Radiance(bs, new Ray3(pos, dir), 0, rng);
                sh.AddSample(dir, li, 4f * MathF.PI / n);
            }
            group.Baked.Add(sh);
        }
    }

    /// <summary>Bakes direct + indirect irradiance into <c>Mesh.Colors</c> (per-vertex). Modifies the renderer's mesh in place.</summary>
    public static void BakeVertexLighting(Scene scene, MeshRenderer renderer, BakeSettings? settings = null)
    {
        settings ??= new BakeSettings();
        var mesh = renderer.Mesh ?? throw new InvalidOperationException("Renderer has no mesh.");
        using var bs = new BakeScene(scene, settings);
        var rng = new Random(settings.Seed);
        var world = renderer.Transform.WorldMatrix;
        var colors = new Color[mesh.Vertices.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            var p = Vector3.Transform(mesh.Vertices[i], world);
            var nObj = i < mesh.Normals.Length ? mesh.Normals[i] : Vector3.UnitY;
            var n = MathUtil.SafeNormalize(Vector3.TransformNormal(nObj, world), Vector3.UnitY);
            var origin = p + n * 0.01f;
            var e = Direct(bs, origin, n);
            var ind = Vector3.Zero;
            int samples = Math.Max(1, settings.VertexSamples);
            for (int s = 0; s < samples; s++) ind += Radiance(bs, new Ray3(origin, CosineHemisphere(n, rng)), 0, rng);
            e += ind / samples;
            colors[i] = new Color(e.X, e.Y, e.Z, 1f);
        }
        mesh.Colors = colors;
        mesh.MarkDirty();
    }

    /// <summary>Renders the environment around the probe into its cubemap.</summary>
    public static void BakeReflectionProbe(Scene scene, ReflectionProbe probe, BakeSettings? settings = null)
    {
        settings ??= new BakeSettings();
        using var bs = new BakeScene(scene, settings);
        var rng = new Random(settings.Seed);
        var cube = new CubemapData(Math.Max(4, probe.Resolution));
        var origin = probe.ProbeCenter;
        for (int f = 0; f < 6; f++)
            for (int y = 0; y < cube.Size; y++)
                for (int x = 0; x < cube.Size; x++)
                {
                    var li = Radiance(bs, new Ray3(origin, cube.TexelDirection(f, x, y)), Math.Max(0, settings.Bounces), rng);
                    cube.Faces[f][y * cube.Size + x] = new Color(li.X, li.Y, li.Z, 1f);
                }
        probe.Cubemap = cube;
    }

    // ------------------------------------------------------------------ transport

    static Vector3 Sky(BakeScene bs) => bs.Settings.SkyColor.ToVector3() * bs.Settings.SkyIntensity;

    /// <summary>Radiance leaving the first surface hit by the ray (toward the ray origin), or the sky.</summary>
    static Vector3 Radiance(BakeScene bs, in Ray3 ray, int depth, Random rng)
    {
        if (!bs.Tracer.Raycast(ray, bs.Settings.MaxDistance, out var hit)) return Sky(bs);
        var albedo = hit.MeshId >= 0 && hit.MeshId < bs.Albedo.Count ? bs.Albedo[hit.MeshId] : new Vector3(0.7f);
        var p = hit.Point + hit.Normal * 0.01f;
        var e = Direct(bs, p, hit.Normal);
        if (depth < bs.Settings.Bounces)
            e += Radiance(bs, new Ray3(p, CosineHemisphere(hit.Normal, rng)), depth + 1, rng);
        else
            e += Sky(bs) * 0.5f; // terminal ambient: rough sky visibility
        return albedo * e;
    }

    static Vector3 Direct(BakeScene bs, Vector3 p, Vector3 n)
    {
        var sum = Vector3.Zero;
        foreach (var l in bs.Lights)
        {
            Vector3 toLight; float dist = bs.Settings.MaxDistance; float atten = 1f;
            switch (l.Type)
            {
                case LightType.Directional:
                    toLight = -l.Direction; break;
                case LightType.Area:
                    {
                        // use the rectangle center + a fixed 2x2 jitter for soft-ish shadows
                        var c = l.Transform.WorldPosition;
                        var d0 = c - p; dist = d0.Length(); toLight = d0 / MathF.Max(dist, 1e-4f);
                        atten = RangeAtten(dist, l.Range);
                        break;
                    }
                default:
                    {
                        var d0 = l.Transform.WorldPosition - p; dist = d0.Length(); toLight = d0 / MathF.Max(dist, 1e-4f);
                        atten = RangeAtten(dist, l.Range);
                        if (l.Type == LightType.Spot)
                        {
                            float cd = Vector3.Dot(-toLight, l.Direction);
                            float outer = MathF.Cos(l.SpotAngle * 0.5f * MathUtil.Deg2Rad), inner = MathF.Cos(l.InnerSpotAngle * 0.5f * MathUtil.Deg2Rad);
                            atten *= MathUtil.SmoothStep(outer, inner, cd);
                        }
                        break;
                    }
            }
            float ndl = MathF.Max(Vector3.Dot(n, toLight), 0f);
            if (ndl <= 0f || atten <= 0f) continue;
            if (l.CastShadows && bs.Tracer.Occluded(new Ray3(p, toLight), dist - 0.02f)) continue;
            sum += l.Radiance * (ndl * atten);
        }
        return sum;
    }

    static float RangeAtten(float dist, float range)
    {
        float x = MathUtil.Saturate(1f - MathF.Pow(dist / MathF.Max(range, 1e-3f), 4f));
        return x * x / (dist * dist + 1f);
    }

    // ------------------------------------------------------------------ sampling
    static Vector3 UniformSphere(Random rng)
    {
        float z = 1f - 2f * (float)rng.NextDouble(), a = 2f * MathF.PI * (float)rng.NextDouble();
        float r = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
        return new Vector3(r * MathF.Cos(a), z, r * MathF.Sin(a));
    }

    static Vector3 CosineHemisphere(Vector3 n, Random rng)
    {
        float u1 = (float)rng.NextDouble(), u2 = (float)rng.NextDouble();
        float r = MathF.Sqrt(u1), phi = 2f * MathF.PI * u2;
        var t = MathUtil.AnyPerpendicular(n); var b = Vector3.Cross(n, t);
        return Vector3.Normalize(t * (r * MathF.Cos(phi)) + b * (r * MathF.Sin(phi)) + n * MathF.Sqrt(MathF.Max(0f, 1f - u1)));
    }
}
