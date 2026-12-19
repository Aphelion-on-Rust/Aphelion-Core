using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;

namespace Aphelion.Rendering;

/// <summary>Scene system that gathers renderable data into a <see cref="RenderFrame"/> each tick.</summary>
public sealed class RenderSystem : ISceneSystem
{
    Scene _scene = null!;
    int _viewW = 1280, _viewH = 720;
    float _fps = 60f;

    public int Order => 1000;
    public RenderFrame Frame { get; } = new();
    /// <summary>Constant ambient used when no probes are present.</summary>
    public Color AmbientColor { get; set; } = new(0.25f, 0.27f, 0.32f, 1f);

    public void Initialize(Scene scene) { _scene = scene; }
    /// <summary>Whether this scene draws the DebugOverlay (set by Game: only the top-most scene does).</summary>
    public bool DrawOverlay { get; set; } = true;
    public int ViewportWidth => _viewW;
    public int ViewportHeight => _viewH;
    public void SetViewport(int width, int height) { _viewW = width; _viewH = Math.Max(1, height); }
    public void FixedUpdate(float fixedDt) { }
    public void Shutdown() { }

    public void Update(float dt)
    {
        var f = Frame;
        f.Clear();
        if (dt > 1e-5f) _fps = MathUtil.Lerp(_fps, 1f / dt, 0.05f);
        if (DrawOverlay) Aphelion.Text.DebugOverlay.Build(f.Overlay, _fps);
        f.FrameIndex++;

        var cam = _scene.MainCamera;
        if (cam == null || cam.Entity.IsDestroyed)
        {
            foreach (var c in _scene.FindComponents<Camera>()) { cam = c; break; }
        }
        if (cam == null) return;

        Setup(f, cam);
        Build(f, cam);

        // Additional cameras (minimaps, split screen): each gets its own frame with its own viewport rectangle.
        int used = 0;
        foreach (var extra in _scene.FindComponents<Camera>())
        {
            if (extra == cam || !extra.Enabled) continue;
            if (used >= ExtraFrames.Count) ExtraFrames.Add(new RenderFrame());
            var ef = ExtraFrames[used++];
            ef.Clear(); ef.FrameIndex = f.FrameIndex;
            Setup(ef, extra);
            Build(ef, extra);
        }
        if (ExtraFrames.Count > used) ExtraFrames.RemoveRange(used, ExtraFrames.Count - used);
    }

    /// <summary>Frames for cameras other than the main one, drawn after the main frame.</summary>
    public List<RenderFrame> ExtraFrames { get; } = new();

    void Setup(RenderFrame f, Camera cam)
    {
        var r = cam.ViewportRect;
        cam.Aspect = (r.Z * _viewW) / MathF.Max(r.W * _viewH, 1f);
        f.Camera = cam;
        f.ViewportRect = r;
        f.View = cam.ViewMatrix; f.Projection = cam.ProjectionMatrix; f.ViewProjection = f.View * f.Projection;
        f.CameraPosition = cam.Transform.WorldPosition;
        f.ClearColor = cam.ClearColor;
        f.ClearColorEnabled = cam.ClearEnabled;
        f.PostEffects.AddRange(cam.PostEffects);
    }

    static bool Sees(Camera cam, Entity e) => ((cam.CullingMask >> e.Layer) & 1u) != 0;

    void Build(RenderFrame f, Camera cam)
    {
        // Lights
        foreach (var l in _scene.FindComponents<Light>())
        {
            if (!l.Enabled || l.Mode == LightMode.Baked) continue; // baked lights are already in the data
            var ld = new LightData
            {
                Type = l.Type == LightType.Area ? LightType.Point : l.Type,
                Position = l.Transform.WorldPosition,
                Direction = l.Direction,
                Radiance = l.Radiance,
                Range = l.Range,
                SpotOuterCos = MathF.Cos(l.SpotAngle * 0.5f * MathUtil.Deg2Rad),
                SpotInnerCos = MathF.Cos(l.InnerSpotAngle * 0.5f * MathUtil.Deg2Rad),
                CastShadows = l.CastShadows
            };
            f.Lights.Add(ld);
        }
        if (f.Lights.Count > BuiltinShaders.MaxLights) f.Lights.RemoveRange(BuiltinShaders.MaxLights, f.Lights.Count - BuiltinShaders.MaxLights);

        foreach (var p in _scene.FindComponents<ReflectionProbe>()) f.ReflectionProbes.Add(p);

        var probeGroups = new List<LightProbeGroup>(_scene.FindComponents<LightProbeGroup>());
        var defaultAmbient = SphericalHarmonics9.FromConstant(AmbientColor).ConvolveCosine();

        // Meshes
        foreach (var mr in _scene.FindComponents<MeshRenderer>())
        {
            if (!mr.Enabled || !mr.Visible) continue;
            if (((cam.CullingMask >> mr.Entity.Layer) & 1u) == 0) continue;
            var mesh = mr.ActiveMesh; var mat = mr.ActiveMaterial;
            if (mesh == null || mat == null) continue;

            var world = mr.Transform.WorldMatrix;
            var ambient = defaultAmbient;
            if (mat.Shader.UsesLighting && probeGroups.Count > 0)
            {
                var pos = world.Translation;
                foreach (var g in probeGroups)
                {
                    var sh = g.Sample(pos);
                    if (sh.HasValue) { ambient = sh.Value.ConvolveCosine(); break; }
                }
            }
            f.Meshes.Add(new MeshDrawItem
            {
                Mesh = mesh, Material = mat, World = world, Ambient = ambient,
                CastShadows = mr.CastShadows, ReceiveShadows = mr.ReceiveShadows
            });
        }

        // Sprites
        foreach (var sr in _scene.FindComponents<SpriteRenderer>())
        {
            if (!sr.Enabled || sr.Sprite == null) continue;
            if (((cam.CullingMask >> sr.Entity.Layer) & 1u) == 0) continue;
            var world = sr.Transform.WorldMatrix;
            f.Sprites.Add(new SpriteDrawItem
            {
                Sprite = sr.Sprite, Material = sr.Material, World = world, Size = sr.Size, PivotOverride = sr.PivotOverride, Tint = sr.Tint,
                FlipX = sr.FlipX, FlipY = sr.FlipY, SortingLayer = sr.SortingLayer, Order = sr.OrderInLayer,
                Depth = world.Translation.Z
            });
        }
        foreach (var tm in _scene.FindComponents<Aphelion.Tilemaps.Tilemap>())
            if (tm.Enabled && Sees(cam, tm.Entity)) tm.AppendSprites(f.Sprites, cam);
        foreach (var sb in _scene.FindComponents<ShapeBatch>())
            if (sb.Enabled && Sees(cam, sb.Entity)) sb.AppendSprites(f.Sprites);
        foreach (var tr in _scene.FindComponents<Aphelion.Text.TextRenderer>())
            if (tr.Enabled && Sees(cam, tr.Entity)) tr.AppendSprites(f.Sprites);
        foreach (var ps in _scene.FindComponents<Aphelion.Effects.ParticleSystem>())
            if (ps.Enabled && Sees(cam, ps.Entity)) ps.AppendSprites(f.Sprites);

        f.Sprites.Sort(static (a, b) =>
        {
            int c = a.SortingLayer.CompareTo(b.SortingLayer);
            if (c != 0) return c;
            c = a.Order.CompareTo(b.Order);
            return c != 0 ? c : a.Depth.CompareTo(b.Depth);
        });

        // Opaque first, then transparent by queue.
        f.Meshes.Sort(static (a, b) => a.Material.RenderQueue.CompareTo(b.Material.RenderQueue));
    }
}
