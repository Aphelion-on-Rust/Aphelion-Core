using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Aphelion;
using Aphelion.Effects;
using Aphelion.Iso2D;
using Aphelion.Lighting;
using Aphelion.Mathematics;
using Aphelion.Physics;
using Aphelion.Physics2D;
using Aphelion.RayTracing;
using Aphelion.Rendering;
using Aphelion.Rendering.ShaderGraphs;
using Aphelion.Tweening;
using Aphelion.Audio;
using Aphelion.UI;
using Aphelion.Imaging;
using Aphelion.Coroutines;
using Aphelion.Utilities;
using System.Collections;
using Xunit;

namespace Aphelion.Core.Tests;

public class TransformTests
{
    [Fact]
    public void ChildWorldPositionFollowsParent()
    {
        var scene = new Scene();
        var parent = scene.CreateEntity("p", new Vector3(10, 0, 0));
        var child = scene.CreateEntity("c");
        child.Transform.SetParent(parent.Transform);
        child.Transform.LocalPosition = new Vector3(0, 5, 0);
        Assert.Equal(new Vector3(10, 5, 0), child.Transform.WorldPosition);
        parent.Transform.LocalPosition = new Vector3(20, 0, 0);
        Assert.Equal(new Vector3(20, 5, 0), child.Transform.WorldPosition);
    }

    [Fact]
    public void ForwardIsMinusZ() =>
        Assert.True(Vector3.Distance(new Scene().CreateEntity("e").Transform.Forward, -Vector3.UnitZ) < 1e-5f);
}

public class IsoTests
{
    [Fact]
    public void ProjectionRoundTrips()
    {
        var p = new IsoProjection();
        var w = p.GridToWorld2D(3, 7);
        var g = p.WorldToGrid(w);
        Assert.InRange(g.X, 2.999f, 3.001f);
        Assert.InRange(g.Y, 6.999f, 7.001f);
    }

    [Fact]
    public void NearerCellsHaveLargerDepth() =>
        Assert.True(IsoProjection.DepthKey(5, 5) > IsoProjection.DepthKey(2, 2));

    [Fact]
    public void AStarRoutesAroundWall()
    {
        var grid = new IsoGrid(8, 8);
        for (int y = 0; y < 7; y++) grid.SetBlocked(4, y, true);
        var path = AStar.FindPath(grid, new Cell(0, 0), new Cell(7, 0));
        Assert.NotNull(path);
        Assert.Contains(new Cell(4, 7), path!);
    }

    [Fact]
    public void AStarReturnsNullWhenSealed()
    {
        var grid = new IsoGrid(5, 5);
        for (int y = 0; y < 5; y++) grid.SetBlocked(2, y, true);
        Assert.Null(AStar.FindPath(grid, new Cell(0, 0), new Cell(4, 4)));
    }

    [Fact]
    public void GridPlacementRespectsFootprints()
    {
        var grid = new IsoGrid(6, 6);
        int id = grid.Place(1, 1, 2, 2);
        Assert.NotEqual(0, id);
        Assert.Equal(0, grid.Place(2, 2, 1, 1));
        Assert.False(grid.IsWalkable(2, 2));
        grid.Remove(id);
        Assert.True(grid.IsWalkable(2, 2));
    }
}

public class CollisionTests
{
    static ShapeInstance3D S(IConvexShape3D s, Vector3 p) => new(s, p, Quaternion.Identity, 1f);

    [Fact]
    public void SpheresReportDepthAndNormal()
    {
        var gjk = new GjkEpa3D();
        Assert.True(gjk.Collide(S(new SphereShape(1), Vector3.Zero), S(new SphereShape(1), new Vector3(1.5f, 0, 0)), out var c));
        Assert.InRange(c.Depth, 0.45f, 0.55f);
        Assert.True(c.Normal.X > 0.99f);
    }

    [Fact]
    public void SeparatedShapesDoNotCollide()
    {
        var gjk = new GjkEpa3D();
        Assert.False(gjk.Intersects(S(new BoxShape(Vector3.One), Vector3.Zero), S(new SphereShape(1), new Vector3(5, 0, 0))));
    }

    [Fact]
    public void EveryShapeTypeOverlapsASphereAtItsCenter()
    {
        var gjk = new GjkEpa3D();
        IConvexShape3D[] shapes =
        {
            new BoxShape(Vector3.One), new CapsuleShape(0.5f, 1), new CylinderShape(1, 1), new ConeShape(1, 1),
            PrismShape.Regular(3, 1, 1), PrismShape.Regular(6, 1, 1),
            new ConvexHullShape(new[] { new Vector3(-1,-1,-1), new Vector3(1,-1,-1), new Vector3(0,1,0), new Vector3(0,-1,1) })
        };
        foreach (var s in shapes)
            Assert.True(gjk.Intersects(S(s, Vector3.Zero), S(new SphereShape(0.3f), new Vector3(0.1f, 0, 0))), s.GetType().Name);
    }

    [Fact]
    public void BoxesPenetrationDepth()
    {
        var gjk = new GjkEpa3D();
        Assert.True(gjk.Collide(S(new BoxShape(Vector3.One), Vector3.Zero), S(new BoxShape(Vector3.One), new Vector3(1.5f, 0, 0)), out var c));
        Assert.InRange(c.Depth, 0.45f, 0.55f);
    }

    [Fact]
    public void Circle2DVsBox2D()
    {
        var gjk = new GjkEpa2D();
        var circle = new ShapeInstance2D(new CircleShape2D(1), new Vector2(1.5f, 0), 0);
        var box = new ShapeInstance2D(new BoxShape2D(Vector2.One), Vector2.Zero, 0);
        Assert.True(gjk.Collide(box, circle, out var c));
        Assert.InRange(c.Depth, 0.45f, 0.55f);
        Assert.True(c.Normal.X > 0.99f);
    }

    [Fact]
    public void RaycastHitsSphereAndBox()
    {
        var scene = Game.CreateDefaultScene("t");
        var s = scene.CreateEntity("s", new Vector3(0, 0, -5)); s.AddComponent<SphereCollider>().Radius = 1;
        var b = scene.CreateEntity("b", new Vector3(10, 0, -5)); b.AddComponent<BoxCollider>().Size = new Vector3(2, 2, 2);
        var world = scene.GetSystem<PhysicsWorld3D>()!;
        Assert.True(world.Raycast(new Ray3(Vector3.Zero, -Vector3.UnitZ), 100, out var h1));
        Assert.InRange(h1.Distance, 3.99f, 4.01f);
        Assert.True(world.Raycast(new Ray3(new Vector3(10, 0, 0), -Vector3.UnitZ), 100, out var h2));
        Assert.InRange(h2.Distance, 3.99f, 4.01f);
    }
}

public class PhysicsWorldTests
{
    [Fact]
    public void FallingSphereLandsOnStaticBox()
    {
        var scene = Game.CreateDefaultScene("t");
        var floor = scene.CreateEntity("floor", new Vector3(0, -0.5f, 0));
        floor.AddComponent<BoxCollider>().Size = new Vector3(20, 1, 20);
        var ball = scene.CreateEntity("ball", new Vector3(0, 3, 0));
        ball.AddComponent<SphereCollider>().Radius = 0.5f;
        ball.AddComponent<Rigidbody3D>();

        for (int i = 0; i < 180; i++) scene.FixedStep(1f / 60f);
        float y = ball.Transform.WorldPosition.Y;
        Assert.InRange(y, 0.4f, 0.7f);
    }

    [Fact]
    public void TriggerEventsFire()
    {
        var scene = Game.CreateDefaultScene("t");
        var zone = scene.CreateEntity("zone");
        var zc = zone.AddComponent<BoxCollider>(); zc.IsTrigger = true; zc.Size = new Vector3(4, 4, 4);
        var mover = scene.CreateEntity("mover", new Vector3(10, 0, 0));
        mover.AddComponent<SphereCollider>().Radius = 0.5f;
        var rb = mover.AddComponent<Rigidbody3D>(); rb.IsKinematic = true;

        int enter = 0, exit = 0;
        zc.TriggerEnter += _ => enter++; zc.TriggerExit += _ => exit++;
        scene.FixedStep(1f / 60f);
        mover.Transform.WorldPosition = Vector3.Zero; scene.FixedStep(1f / 60f);
        mover.Transform.WorldPosition = new Vector3(10, 0, 0); scene.FixedStep(1f / 60f);
        Assert.Equal(1, enter);
        Assert.Equal(1, exit);
    }

    [Fact]
    public void CharacterControllerStandsOnGround()
    {
        var scene = Game.CreateDefaultScene("t");
        var floor = scene.CreateEntity("floor", new Vector3(0, -0.5f, 0));
        floor.AddComponent<BoxCollider>().Size = new Vector3(20, 1, 20);
        var hero = scene.CreateEntity("hero", new Vector3(0, 0.5f, 0));
        var cc = hero.AddComponent<CharacterController3D>();
        for (int i = 0; i < 10; i++) cc.Move(new Vector3(0, -0.2f, 0));
        Assert.True(cc.IsGrounded);
        Assert.InRange(hero.Transform.WorldPosition.Y, -0.05f, 0.1f);
    }

    [Fact]
    public void Rigidbody2DStopsAgainstWall()
    {
        var scene = Game.CreateDefaultScene("t");
        var wall = scene.CreateEntity("wall", new Vector3(5, 0, 0));
        wall.AddComponent<BoxCollider2D>().Size = new Vector2(1, 10);
        var ball = scene.CreateEntity("ball");
        ball.AddComponent<CircleCollider2D>().Radius = 0.5f;
        var rb = ball.AddComponent<Rigidbody2D>(); rb.Velocity = new Vector2(10, 0);
        for (int i = 0; i < 120; i++) scene.FixedStep(1f / 60f);
        Assert.True(ball.Transform.WorldPosition.X < 4.6f);
    }
}

public class RenderingTests
{
    [Fact]
    public void LodSwitchesWithDistanceAndHasHysteresis()
    {
        var lod = new LodGroup { CullBelow = 0.01f, Hysteresis = 0.02f };
        var m = Mesh.CreateCube();
        lod.Levels.Add(new LodLevel(0.5f, m)); lod.Levels.Add(new LodLevel(0.2f, m)); lod.Levels.Add(new LodLevel(0.05f, m));
        Assert.Equal(0, lod.Evaluate(0.8f));
        Assert.Equal(1, lod.Evaluate(0.3f));
        Assert.Equal(2, lod.Evaluate(0.1f));
        Assert.Equal(-1, lod.Evaluate(0.001f));
        lod.ForcedLevel = 1; Assert.Equal(1, lod.Evaluate(0.001f));
    }

    [Fact]
    public void ShaderGraphGeneratesGlsl()
    {
        var tint = SG.ColorProperty("uTint", Color.White);
        var fres = SG.Fresnel(SG.Float(3));
        var graph = SG.Lit("Test", SG.Lerp(SG.Swizzle(tint, "rgb"), SG.Rgb(Color.Red), fres), emission: SG.Mul(fres, SG.Rgb(Color.Blue)));
        var prog = graph.Compile();
        Assert.Contains("uniform vec4 uTint;", prog.FragmentSource);
        Assert.Contains("mix(", prog.FragmentSource);
        Assert.Contains("AccumulateLights", prog.FragmentSource);
        Assert.True(prog.UsesLighting);
        Assert.Contains(prog.Properties, p => p.Name == "uTint");
    }

    [Fact]
    public void ConstantEnvironmentShIsRecovered()
    {
        var sh = SphericalHarmonics9.FromConstant(new Color(0.5f, 0.25f, 1f));
        var v = sh.EvaluateDiffuse(Vector3.Normalize(new Vector3(0.3f, 0.8f, -0.2f)));
        Assert.InRange(v.X, 0.49f, 0.51f); Assert.InRange(v.Z, 0.99f, 1.01f);
    }

    [Fact]
    public void ParticlesAreDeterministic()
    {
        ParticleSystem Make()
        {
            var e = new Scene().CreateEntity("p"); var ps = e.AddComponent<ParticleSystem>(); ps.Seed = 42; return ps;
        }
        var a = Make(); var b = Make();
        for (int i = 0; i < 30; i++) { a.Simulate(0.05f); b.Simulate(0.05f); }
        Assert.True(a.Count > 0);
        Assert.Equal(a.Count, b.Count);
        Assert.Equal(a.Particles[0].Position, b.Particles[0].Position);
    }

    [Fact]
    public void HeadlessGameRunsAFixedNumberOfFrames()
    {
        var game = new Game(new GameConfig { MaxFrames = 10, FixedFrameDeltaOverride = 1f / 60f });
        var cam = game.Scene.CreateEntity("cam").AddComponent<Camera>();
        game.Run();
        var backend = (NullRenderBackend)game.Renderer;
        Assert.Equal(10, backend.FramesRendered);
        Assert.NotNull(cam);
    }
}

public class RayTracingTests
{
    static (Vector3[] v, int[] i) Cube()
    {
        var m = Mesh.CreateCube(2f);
        return (m.Vertices, m.Indices);
    }

    [Fact]
    public void ManagedTracerHitsTranslatedCube()
    {
        using var rt = new ManagedRayTracer();
        var (v, i) = Cube();
        rt.AddMesh(v, i, Matrix4x4.CreateTranslation(0, 0, 10), 5);
        rt.Build();
        Assert.True(rt.Raycast(new Ray3(Vector3.Zero, Vector3.UnitZ), 100, out var hit));
        Assert.InRange(hit.T, 8.99f, 9.01f);
        Assert.Equal(5, hit.MeshId);
        Assert.False(rt.Occluded(new Ray3(Vector3.Zero, Vector3.UnitZ), 5));
        Assert.True(rt.Occluded(new Ray3(Vector3.Zero, Vector3.UnitZ), 50));
    }

    [Fact]
    public void NativeMatchesManagedWhenAvailable()
    {
        if (!NativeRayTracer.TryCreate(out var native) || native == null) return; // native lib not built: skip
        using var n = native; using var m = new ManagedRayTracer();
        var (v, i) = Cube();
        var world = Matrix4x4.CreateRotationY(0.4f) * Matrix4x4.CreateTranslation(1, 0.5f, 7);
        n.AddMesh(v, i, world, 1); m.AddMesh(v, i, world, 1);
        n.Build(); m.Build();
        var rng = new Random(3);
        for (int k = 0; k < 200; k++)
        {
            var ray = new Ray3(Vector3.Zero, new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble() - 0.5f, 1));
            bool a = n.Raycast(ray, 100, out var ha), b = m.Raycast(ray, 100, out var hb);
            Assert.Equal(b, a);
            if (a) Assert.InRange(ha.T, hb.T - 1e-3f, hb.T + 1e-3f);
        }
    }

    [Fact]
    public void ProbeInOpenSkyBakesTheSkyColor()
    {
        var scene = Game.CreateDefaultScene("bake");
        var probes = scene.CreateEntity("probes").AddComponent<LightProbeGroup>();
        probes.Positions.Add(Vector3.Zero);
        var settings = new BakeSettings { SkyColor = Color.White, SkyIntensity = 1f, ProbeSamples = 4096, PreferNative = false };
        LightBaker.BakeProbes(scene, probes, settings);
        var sh = probes.Sample(Vector3.Zero)!.Value;
        var d = sh.EvaluateDiffuse(Vector3.UnitY);
        Assert.InRange(d.X, 0.85f, 1.15f);
    }
}

[Collection("global-state")]
public class GeneralPurposeTests
{
    [Fact]
    public void PngRoundTripPreservesPixels()
    {
        var t = new Texture2D(3, 2);
        t.SetPixel(0, 0, Color.Red); t.SetPixel(1, 0, Color.Green); t.SetPixel(2, 0, Color.Blue);
        t.SetPixel(0, 1, new Color(1, 1, 1, 0.5f)); t.SetPixel(1, 1, Color.Black); t.SetPixel(2, 1, Color.Yellow);
        var back = Texture2D.FromPng(t.ToPng());
        Assert.Equal(3, back.Width); Assert.Equal(2, back.Height);
        Assert.Equal(t.Pixels, back.Pixels);
    }

    [Fact]
    public void TilemapParsesRowsAndMergesColliders()
    {
        var scene = Game.CreateDefaultScene("t");
        var map = scene.CreateEntity("map").AddComponent<Aphelion.Tilemaps.Tilemap>();
        map.SetFromRows(new[] { "#.#", "###" }, new Dictionary<char, int> { ['#'] = 1 });
        map.SolidTiles.Add(1);
        Assert.Equal(1, map.Get(0, 0));     // bottom-left comes from the LAST text row
        Assert.Equal(0, map.Get(1, 1));
        var comp = map.GenerateCollider();
        Assert.Equal(3, comp.PartCount);    // top row: two boxes, bottom row: one merged box
    }

    [Fact]
    public void AnimatorAdvancesFramesByTime()
    {
        var scene = Game.CreateDefaultScene("t");
        var e = scene.CreateEntity("a");
        var sr = e.AddComponent<SpriteRenderer>();
        var tex = Texture2D.FromColor(Color.White);
        var frames = new[] { new Sprite(tex), new Sprite(tex), new Sprite(tex) };
        var anim = e.AddComponent<Aphelion.Animation.Animator2D>();
        anim.Add(new Aphelion.Animation.SpriteClip("walk", frames, 10f));
        anim.Play("walk");
        scene.Tick(0.25f);
        Assert.Equal(2, anim.FrameIndex);
        Assert.Same(frames[2], sr.Sprite);
    }

    [Fact]
    public void TweenInterpolatesAndCompletes()
    {
        var scene = Game.CreateDefaultScene("t");
        float v = -1; bool done = false;
        scene.Tweens().Float(0f, 10f, 1f, x => v = x, Aphelion.Tweening.Ease.Linear).OnComplete(() => done = true);
        scene.Tick(0.5f);
        Assert.InRange(v, 4.9f, 5.1f); Assert.False(done);
        scene.Tick(0.6f);
        Assert.Equal(10f, v); Assert.True(done);
    }

    [Fact]
    public void AfterRunsOnce()
    {
        var scene = Game.CreateDefaultScene("t");
        int n = 0;
        scene.Tweens().After(0.2f, () => n++);
        for (int i = 0; i < 10; i++) scene.Tick(0.1f);
        Assert.Equal(1, n);
    }

    [Fact]
    public void BitmapFontHasPixelsAndMeasuresText()
    {
        var font = Aphelion.Text.BitmapFont.Default;
        Assert.Equal(1f, font.Atlas.GetPixel(10, 16).A);          // top row of 'A'
        var size = Aphelion.Text.BitmapFont.Measure("AB\nC");
        Assert.Equal(new Vector2(16, 16), size);
    }

    [Fact]
    public void CameraFollowsAndRespectsLimits()
    {
        var scene = Game.CreateDefaultScene("t");
        var target = scene.CreateEntity("t", new Vector3(1, 0, 0));
        var camE = scene.CreateEntity("c", new Vector3(0, 0, 10));
        var cam = camE.AddComponent<Camera>(); cam.OrthographicSize = 5; cam.Aspect = 16f / 9f;
        var f = camE.AddComponent<CameraFollow2D>();
        f.Target = target.Transform; f.Smoothing = 0f; f.Limits = new Bounds2(Vector2.Zero, new Vector2(20, 20));
        scene.Tick(0.016f);
        var p = camE.Transform.WorldPosition;
        Assert.InRange(p.X, 8.8f, 8.95f);   // clamped so the view stays inside the limits
        Assert.InRange(p.Y, 4.99f, 5.01f);
    }

    [Fact]
    public void DebugOverlayEmitsPixelSpaceSprites()
    {
        Aphelion.Text.DebugOverlay.ClearAll();
        Aphelion.Text.DebugOverlay.Set("t", "HI");
        var list = new List<SpriteDrawItem>();
        var frame = new RenderFrame();
        var rs = new RenderSystem(); rs.Initialize(new Scene());
        rs.Update(0.016f);
        Assert.True(rs.Frame.Overlay.Count >= 2);
        Aphelion.Text.DebugOverlay.ClearAll();
    }
}


public sealed class CounterComponent : Component
{
    [Persist] public int Count;
    [Persist] public string Label { get; set; } = "";
}

[Collection("global-state")]
public class V003Tests
{
    [Fact]
    public void WavRoundTripKeepsSamples()
    {
        var clip = Sfx.Tone(440, 0.1f);
        var back = AudioClip.FromWav(clip.ToWav());
        Assert.Equal(clip.SampleRate, back.SampleRate);
        Assert.Equal(clip.Samples.Length, back.Samples.Length);
        Assert.InRange(back.Samples[200], clip.Samples[200] - 0.001f, clip.Samples[200] + 0.001f);
    }

    [Fact]
    public void AudioSourceFinishesAndReleasesVoice()
    {
        var nb = new NullAudioBackend(); Sound.Backend = nb;
        var scene = Game.CreateDefaultScene("t");
        var src = scene.CreateEntity("s").AddComponent<AudioSource>();
        src.Clip = Sfx.Tone(440, 0.5f);
        src.Play();
        Assert.True(src.IsPlaying); Assert.Equal(1, nb.ActiveVoices);
        scene.Tick(0.3f); Assert.True(src.IsPlaying);
        scene.Tick(0.3f); Assert.False(src.IsPlaying);
        Assert.Equal(0, nb.ActiveVoices);
    }

    [Fact]
    public void OneShotsAndGroupVolumes()
    {
        var nb = new NullAudioBackend(); Sound.Backend = nb;
        var scene = Game.CreateDefaultScene("t");
        Sound.SetGroupVolume("Sfx", 0.5f);
        Sound.PlayOneShot(Sfx.Tone(440, 0.2f), 1f);
        Assert.Equal(1, nb.ActiveVoices);
        Assert.InRange(nb.LastState.Gain, 0.49f, 0.51f);
        scene.Tick(0.3f);
        Assert.Equal(0, nb.ActiveVoices);
        Sound.SetGroupVolume("Sfx", 1f);
    }

    [Fact]
    public void AtlasPacksAndKeepsPixels()
    {
        var a = Texture2D.FromColor(Color.Red, 8); var b = Texture2D.FromColor(Color.Green, 4); var c = Texture2D.FromColor(Color.Blue, 6);
        var atlas = TextureAtlas.Pack(new[] { ("a", a), ("b", b), ("c", c) }, 128, 1);
        foreach (var (name, col) in new[] { ("a", Color.Red), ("b", Color.Green), ("c", Color.Blue) })
        {
            var uv = atlas[name].UvRect;
            var px = atlas.Texture.GetPixel((int)(uv.X * atlas.Texture.Width) + 1, (int)(uv.Y * atlas.Texture.Height) + 1);
            Assert.Equal(col.R, px.R); Assert.Equal(col.G, px.G); Assert.Equal(col.B, px.B);
        }
        Assert.Throws<InvalidOperationException>(() => TextureAtlas.Pack(new[] { ("big", Texture2D.FromColor(Color.Red, 100)) }, 64, 1));
    }

    [Fact]
    public void SaveDataRoundTrips()
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "aphelion-test-" + Guid.NewGuid());
        SaveData.Folder = dir;
        SaveData.Set("score", 1234); SaveData.Set("name", "Ada"); SaveData.Set("pos", new Vector2(1, 2));
        SaveData.Reload();
        Assert.Equal(1234, SaveData.Get("score", 0));
        Assert.Equal("Ada", SaveData.Get("name", ""));
        Assert.Equal(new Vector2(1, 2), SaveData.Get("pos", Vector2.Zero));
        Assert.Equal(7, SaveData.Get("missing", 7));
        SaveData.Folder = System.IO.Path.GetTempPath();
        System.IO.Directory.Delete(dir, true);
    }

    [Fact]
    public void StateSnapshotRestoresPersistedMembersAndTransforms()
    {
        Scene Build(out CounterComponent cc)
        {
            var s = new Scene("s");
            var e = s.CreateEntity("hero");
            cc = e.AddComponent<CounterComponent>();
            e.AddComponent<PersistTransform>();
            return s;
        }
        var old = Build(out var c1);
        c1.Count = 7; c1.Label = "hi";
        old.Find("hero")!.Transform.LocalPosition = new Vector3(1, 2, 3);
        var snap = StateSnapshot.Capture(old);

        var fresh = Build(out var c2);
        int n = snap.Restore(fresh);
        Assert.Equal(7, c2.Count); Assert.Equal("hi", c2.Label);
        Assert.Equal(new Vector3(1, 2, 3), fresh.Find("hero")!.Transform.LocalPosition);
        Assert.Equal(3, n);
    }

    [Fact]
    public void GuiButtonClickAndSlider()
    {
        var g = new Gui();
        g.NewFrame(new Vector2(800, 600), new Vector2(20, 20), mouseDown: true, mousePressed: true);
        g.Begin(10, 10, 200);
        Assert.True(g.Button("OK"));
        Assert.True(g.PointerOverUi);

        g.NewFrame(new Vector2(800, 600), new Vector2(500, 500), false, false);
        g.Begin(10, 10, 200);
        Assert.False(g.Button("OK"));

        g.NewFrame(new Vector2(800, 600), new Vector2(110, 40), true, true);  // press on the slider track (x = middle)
        g.Begin(10, 10, 200);
        float v = g.Slider("V", 0f, 0f, 1f);
        Assert.InRange(v, 0.45f, 0.55f);
    }

    [Fact]
    public void CustomSheetFontMapsGlyphs()
    {
        var sheet = new Texture2D(32, 16);
        var font = Aphelion.Text.BitmapFont.FromSheet(sheet, 8, 8, 'A');
        Assert.Equal(0.25f, font.Glyph('B').UvRect.X);
        Assert.NotNull(font.Glyph('~'));                 // unknown characters fall back to a glyph
        Assert.Equal(new Vector2(16, 8), font.MeasureText("AB"));
    }
}


public sealed class CoRunner : Component
{
    public List<string> Events = new();
    public int Ticks;
    public IEnumerator Routine()
    {
        Events.Add("a");
        yield return new WaitForSeconds(0.5f);
        Events.Add("b");
        yield return null;
        Events.Add("c");
        yield return Inner();
        Events.Add("d");
    }
    IEnumerator Inner() { yield return new WaitForSeconds(0.2f); Events.Add("inner"); }
    public IEnumerator Forever() { while (true) { Ticks++; yield return null; } }
}

public sealed class TimeAccumulator : Component
{
    public float Sum;
    protected override void Update(float dt) => Sum += dt;
}

public enum Mode { Idle, Run }

[Collection("global-state")]
public class V004Tests
{
    [Fact]
    public void CoroutinesWaitNestAndFinishInOrder()
    {
        var scene = Game.CreateDefaultScene("t");
        var r = scene.CreateEntity("e").AddComponent<CoRunner>();
        var co = r.StartCoroutine(r.Routine());
        for (int i = 0; i < 30 && !co.IsFinished; i++) scene.Tick(0.3f);
        Assert.True(co.IsFinished);
        Assert.Equal(new[] { "a", "b", "c", "inner", "d" }, r.Events);
    }

    [Fact]
    public void CoroutineStopsWhenOwnerIsDestroyed()
    {
        var scene = Game.CreateDefaultScene("t");
        var e = scene.CreateEntity("e");
        var r = e.AddComponent<CoRunner>();
        r.StartCoroutine(r.Forever());
        scene.Tick(0.016f); scene.Tick(0.016f);
        int before = r.Ticks;
        Assert.True(before >= 1);
        e.Destroy();
        scene.Tick(0.016f); scene.Tick(0.016f); scene.Tick(0.016f);
        Assert.True(r.Ticks <= before + 1);
    }

    [Fact]
    public void TimeScaleScalesAndPauses()
    {
        var game = new Game(new GameConfig());
        var acc = game.Scene.CreateEntity("e").AddComponent<TimeAccumulator>();
        game.Step(0.1f); game.Step(0.1f);
        Assert.InRange(acc.Sum, 0.199f, 0.201f);
        game.TimeScale = 0f; game.Step(0.1f);
        Assert.InRange(acc.Sum, 0.199f, 0.201f);
        game.TimeScale = 0.5f; game.Step(0.1f);
        Assert.InRange(acc.Sum, 0.249f, 0.251f);
    }

    [Fact]
    public void InputMapCombinesKeysAxesAndGamepad()
    {
        Input.State = new InputState();
        var map = new InputMap();
        map.Action("jump").Key(Key.Space).Button(GamepadButton.A);
        map.Axis("move").Keys(Key.A, Key.D).Stick(GamepadAxis.LeftX);

        Assert.False(map["jump"].IsDown);
        Input.State.SetKey(Key.Space, true);
        Assert.True(map["jump"].IsDown); Assert.True(map["jump"].WasPressed);
        Input.State.BeginFrame();
        Assert.True(map["jump"].IsDown); Assert.False(map["jump"].WasPressed);
        Input.State.SetKey(Key.Space, false);
        Assert.False(map["jump"].IsDown);

        Input.State.SetButton(GamepadButton.A, true);
        Assert.True(map["jump"].WasPressed);

        Input.State.SetAxis(GamepadAxis.LeftX, 0.05f);
        Assert.Equal(0f, map.GetAxis("move"));                  // inside the deadzone
        Input.State.SetAxis(GamepadAxis.LeftX, 0.8f);
        Assert.InRange(map.GetAxis("move"), 0.79f, 0.81f);
        Input.State.SetKey(Key.D, true);
        Assert.Equal(1f, map.GetAxis("move"));                  // clamped
        Input.State = new InputState();
    }

    [Fact]
    public void PoolReusesInstances()
    {
        int created = 0;
        var pool = new ObjectPool<object>(() => { created++; return new object(); }, prewarm: 2);
        Assert.Equal(2, pool.FreeCount);
        var a = pool.Get(); var b = pool.Get(); var c = pool.Get();
        Assert.Equal(3, created);
        pool.Release(a);
        Assert.Same(a, pool.Get());
    }

    [Fact]
    public void EntityPoolTogglesActive()
    {
        var scene = new Scene();
        var pool = new EntityPool(scene, s => s.CreateEntity("bullet"), prewarm: 1);
        var e = pool.Get(new Vector3(1, 2, 0));
        Assert.True(e.ActiveSelf); Assert.Equal(new Vector3(1, 2, 0), e.Transform.WorldPosition);
        pool.Release(e);
        Assert.False(e.ActiveSelf);
    }

    [Fact]
    public void RngIsDeterministicPerSeed()
    {
        var a = new Rng(42); var b = new Rng(42);
        for (int i = 0; i < 20; i++) Assert.Equal(a.Range(0f, 10f), b.Range(0f, 10f));
        var list = new List<int> { 1, 2, 3, 4, 5 };
        new Rng(1).Shuffle(list);
        Assert.Equal(15, list.Sum());
        Assert.InRange(new Rng(3).InUnitCircle().Length(), 0f, 1.0001f);
    }

    [Fact]
    public void StateMachineRunsEnterUpdateExit()
    {
        var log = new List<string>();
        var sm = new StateMachine<Mode>()
            .On(Mode.Idle, () => log.Add("+idle"), dt => log.Add("idle"), () => log.Add("-idle"))
            .On(Mode.Run, () => log.Add("+run"), null, () => log.Add("-run"));
        sm.Change(Mode.Idle); sm.Update(0.5f); sm.Change(Mode.Run);
        Assert.Equal(new[] { "+idle", "idle", "-idle", "+run" }, log);
        Assert.Equal(Mode.Idle, sm.Previous); Assert.Equal(0f, sm.TimeInState);
    }

    [Fact]
    public void PrefabLibrarySpawnsByName()
    {
        var lib = new PrefabLibrary().Add("coin", (s, p) => s.CreateEntity("coin", p));
        var e = lib.Spawn(new Scene(), "coin", new Vector3(3, 4, 0));
        Assert.Equal("coin", e.Name);
        Assert.Throws<KeyNotFoundException>(() => lib.Spawn(new Scene(), "nope"));
    }

    [Fact]
    public void CameraScreenWorldRoundTrip()
    {
        var scene = new Scene();
        var e = scene.CreateEntity("cam", new Vector3(10, 5, 10));
        var cam = e.AddComponent<Camera>(); cam.OrthographicSize = 5; cam.Aspect = 16f / 9f;
        var vp = new Vector2(1600, 900);
        var center = cam.ScreenToWorld(new Vector2(800, 450), vp);
        Assert.InRange(center.X, 9.99f, 10.01f); Assert.InRange(center.Y, 4.99f, 5.01f);
        var topLeft = cam.ScreenToWorld(Vector2.Zero, vp);
        Assert.InRange(topLeft.X, 10f - 5f * 16f / 9f - 0.01f, 10f - 5f * 16f / 9f + 0.01f);
        Assert.InRange(topLeft.Y, 9.99f, 10.01f);
        var back = cam.WorldToScreen(topLeft, vp);
        Assert.InRange(back.X, -0.5f, 0.5f); Assert.InRange(back.Y, -0.5f, 0.5f);
    }
}


[Collection("global-state")]
public class V005Tests
{
    [Fact]
    public void GuiRowPlacesWidgetsSideBySide()
    {
        var g = new Gui();
        // click inside the SECOND column: x = 10 + colW(97) + spacing(6) + a few pixels
        g.NewFrame(new Vector2(800, 600), new Vector2(125, 20), true, true);
        g.Begin(10, 10, 200);
        g.BeginRow(2);
        bool first = g.Button("A");
        bool second = g.Button("B");
        Assert.False(first);
        Assert.True(second);
        // after the row the cursor moved down by one button height + spacing
        Assert.InRange(g.CursorY, 10f + 32f, 10f + 32f + 7f);
    }

    [Fact]
    public void GuiTextFieldTypesDeletesAndSubmits()
    {
        Input.State = new InputState();
        var g = new Gui(); string v = "";
        var vp = new Vector2(800, 600);

        Input.State.AddChar('H'); Input.State.AddChar('i');
        g.NewFrame(vp, new Vector2(20, 20), true, true); g.Begin(10, 10, 200);
        g.TextField("n", ref v);
        Assert.Equal("Hi", v); Assert.True(g.WantsKeyboard);

        Input.State.BeginFrame(); Input.State.SetKey(Key.Backspace, true);
        g.NewFrame(vp, new Vector2(20, 20), false, false); g.Begin(10, 10, 200);
        g.TextField("n", ref v);
        Assert.Equal("H", v);

        Input.State.BeginFrame(); Input.State.SetKey(Key.Backspace, false); Input.State.SetKey(Key.Enter, true);
        g.NewFrame(vp, new Vector2(20, 20), false, false); g.Begin(10, 10, 200);
        Assert.True(g.TextField("n", ref v));
        Assert.False(g.WantsKeyboard);
        Input.State = new InputState();
    }

    [Fact]
    public void TorqueSpinsAFreeBody()
    {
        var scene = Game.CreateDefaultScene("t");
        var e = scene.CreateEntity("b");
        e.AddComponent<BoxCollider2D>();
        var rb = e.AddComponent<Rigidbody2D>(); rb.GravityScale = 0; rb.FreezeRotation = false;
        rb.AddTorque(50f);
        for (int i = 0; i < 30; i++) scene.FixedStep(1f / 60f);
        Assert.True(rb.AngularVelocity > 0.1f);
        Assert.True(MathF.Abs(rb.Rotation) > 0.01f);
    }

    [Fact]
    public void FrozenBodiesNeverSpin()
    {
        var scene = Game.CreateDefaultScene("t");
        var e = scene.CreateEntity("b");
        var rb = e.AddComponent<Rigidbody2D>(); rb.GravityScale = 0;
        rb.AddTorque(50f);
        for (int i = 0; i < 30; i++) scene.FixedStep(1f / 60f);
        Assert.Equal(0f, rb.AngularVelocity);
    }

    [Fact]
    public void HingePendulumKeepsItsLength()
    {
        var scene = Game.CreateDefaultScene("t");
        scene.GetSystem<PhysicsWorld2D>()!.Gravity = new Vector2(0, -9.81f);
        var bob = scene.CreateEntity("bob", new Vector3(3, 0, 0));
        var rb = bob.AddComponent<Rigidbody2D>();
        var hinge = bob.AddComponent<HingeJoint2D>();
        hinge.AnchorA = new Vector2(-3, 0);       // local anchor: world (0,0) at start
        hinge.AnchorB = Vector2.Zero;             // no Connected body => world point
        scene.Tick(0.016f);                       // OnStart: unfreezes rotation
        for (int i = 0; i < 180; i++) scene.FixedStep(1f / 60f);
        var p = rb.Position;
        Assert.InRange(p.Length(), 2.7f, 3.3f);
        Assert.True(p.Y < -0.5f);                 // it swung down
    }

    [Fact]
    public void DistanceJointHoldsRodLength()
    {
        var scene = Game.CreateDefaultScene("t");
        scene.GetSystem<PhysicsWorld2D>()!.Gravity = new Vector2(0, -9.81f);
        var weight = scene.CreateEntity("w", new Vector3(0, -2, 0));
        var rb = weight.AddComponent<Rigidbody2D>();
        var j = weight.AddComponent<DistanceJoint2D>();
        j.AnchorA = Vector2.Zero; j.AnchorB = new Vector2(0, 0); j.Distance = 2f;
        for (int i = 0; i < 120; i++) scene.FixedStep(1f / 60f);
        Assert.InRange(rb.Position.Length(), 1.85f, 2.15f);
    }

    [Fact]
    public void RopeDoesNotPushAndSpringOscillates()
    {
        var scene = Game.CreateDefaultScene("t");
        // rope: body starts closer than Distance and must not be pushed away
        var a = scene.CreateEntity("a", new Vector3(0.5f, 0, 0));
        var rbA = a.AddComponent<Rigidbody2D>(); rbA.GravityScale = 0;
        var rope = a.AddComponent<DistanceJoint2D>(); rope.Distance = 3f; rope.OnlyWhenStretched = true;
        for (int i = 0; i < 30; i++) scene.FixedStep(1f / 60f);
        Assert.InRange(rbA.Position.X, 0.49f, 0.51f);

        // spring: stretched body is pulled back toward the rest length
        var b = scene.CreateEntity("b", new Vector3(5, 0, 0));
        var rbB = b.AddComponent<Rigidbody2D>(); rbB.GravityScale = 0;
        var spring = b.AddComponent<DistanceJoint2D>(); spring.Distance = 2f; spring.Frequency = 1.5f;
        for (int i = 0; i < 20; i++) scene.FixedStep(1f / 60f);
        Assert.True(rbB.Position.X < 5f);
    }

    [Fact]
    public void PostEffectsExposeTweenableProperties()
    {
        var v = PostFx.Vignette(0.4f);
        Assert.Equal(0.4f, v.GetFloat("uStrength"));
        Assert.Contains("gl_VertexID", v.Shader.VertexSource);
        Assert.Contains("uResolution", v.Shader.FragmentSource);
        var fade = PostFx.Fade(Color.Black, 1f);
        fade.SetFloat("uAmount", 0.25f);
        Assert.Equal(0.25f, fade.GetFloat("uAmount"));
        var cam = new Scene().CreateEntity("c").AddComponent<Camera>();
        cam.PostEffects.Add(v); cam.PostEffects.Add(fade);
        var scene = Game.CreateDefaultScene("t");
        var c2 = scene.CreateEntity("cam").AddComponent<Camera>();
        c2.PostEffects.Add(v);
        var rs = scene.GetSystem<RenderSystem>()!;
        scene.Tick(0.016f);
        Assert.Single(rs.Frame.PostEffects);
    }
}

public class V010Tests
{
    const string Fnt = @"info face=""Test"" size=16
common lineHeight=16 base=13 scaleW=64 scaleH=64 pages=1
page id=0 file=""test.png""
chars count=3
char id=65 x=0 y=0 width=10 height=12 xoffset=1 yoffset=2 xadvance=12 page=0 chnl=15
char id=66 x=10 y=0 width=8 height=12 xoffset=0 yoffset=2 xadvance=10 page=0 chnl=15
char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0 xadvance=6 page=0 chnl=15
kernings count=1
kerning first=65 second=66 amount=-2";

    [Fact]
    public void BmFontParsesMetricsAndKerning()
    {
        var font = Aphelion.Text.BitmapFont.FromBmFont(new Texture2D(64, 64), Fnt);
        Assert.True(font.IsProportional);
        Assert.Equal(16, font.CellHeight);                         // line height
        Assert.Equal(12f, font.LineWidth("A"));
        Assert.Equal(20f, font.LineWidth("AB"));                   // 12 - 2 (kerning) + 10
        Assert.Equal(18f, font.LineWidth("A A") - 6f);             // space has an advance but draws nothing
        var size = font.MeasureText("AB\nA", 2f);
        Assert.Equal(40f, size.X); Assert.Equal(64f, size.Y);      // widest line 20 px, two 16 px lines, scale 2
        Assert.Throws<System.IO.InvalidDataException>(() => Aphelion.Text.BitmapFont.FromBmFont(new Texture2D(8, 8), "info face=x"));
    }

    [Fact]
    public void AnimatedTilesCycleThroughFrames()
    {
        var scene = Game.CreateDefaultScene("t");
        var map = scene.CreateEntity("m").AddComponent<Aphelion.Tilemaps.Tilemap>();
        map.TileSet = new Aphelion.Tilemaps.TileSet(new Texture2D(48, 16), 16, 16, 1f);   // 3 tiles: ids 1..3
        map.SetFromIds(new[] { new[] { 1 } });
        map.AddTileAnimation(1, new[] { 1, 2, 3 }, 10f);
        Assert.Equal(1, map.ResolveTile(1));
        scene.Tick(0.15f);                                          // frame index 1
        Assert.Equal(2, map.ResolveTile(1));
        scene.Tick(0.1f);                                           // 0.25 s => frame index 2
        Assert.Equal(3, map.ResolveTile(1));
        Assert.Equal(3, map.ResolveTile(3));                        // non-animated ids are untouched
    }
}
