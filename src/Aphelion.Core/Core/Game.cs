using System;
using System.Collections.Generic;
using System.Diagnostics;
using Aphelion.Physics;
using Aphelion.Physics2D;
using Aphelion.Rendering;

namespace Aphelion;

/// <summary>
/// Application entry point. Owns the window backend and a stack of scenes (several can run at once, e.g. a world plus a HUD).
/// Without a real render backend the game runs headless (NullRenderBackend).
/// </summary>
public class Game
{
    readonly List<Scene> _scenes = new();

    public GameConfig Config { get; }
    public GameTime Time { get; } = new();
    /// <summary>The primary (first) scene.</summary>
    public Scene Scene => _scenes.Count > 0 ? _scenes[0] : (_fallback ??= CreateDefaultScene("Empty"));
    /// <summary>All active scenes, drawn bottom to top.</summary>
    public IReadOnlyList<Scene> Scenes => _scenes;
    public IRenderBackend Renderer { get; private set; }
    public bool IsRunning { get; private set; }
    /// <summary>Multiplies the time passed to physics, FixedUpdate, Update, tweens, coroutines. 0 pauses gameplay (UI and rendering keep running).</summary>
    public float TimeScale { get; set; } = 1f;
    /// <summary>If set, exceptions thrown by gameplay code during a frame are passed here instead of crashing the loop (used by the dev host).</summary>
    public Action<Exception>? ExceptionHandler { get; set; }

    double _accumulator;
    Scene? _fallback;

    public Game(GameConfig? config = null, IRenderBackend? renderer = null)
    {
        Config = config ?? new GameConfig();
        Renderer = renderer ?? new NullRenderBackend();
        _scenes.Add(CreateDefaultScene("Main"));
    }

    /// <summary>Creates a scene with the standard systems (physics 2D/3D, tweens, coroutines, audio, render gatherer, GUI).</summary>
    public static Scene CreateDefaultScene(string name)
    {
        var s = new Scene(name);
        s.AddSystem(new PhysicsWorld3D());
        s.AddSystem(new PhysicsWorld2D());
        s.AddSystem(new Aphelion.Tweening.TweenSystem());
        s.AddSystem(new Aphelion.Coroutines.CoroutineSystem());
        s.AddSystem(new Aphelion.Audio.AudioSystem());
        s.AddSystem(new RenderSystem());
        s.AddSystem(new Aphelion.UI.GuiSystem());
        return s;
    }

    // ------------------------------------------------------------------ scene stack
    /// <summary>Replaces ALL scenes with <paramref name="scene"/>.</summary>
    public void LoadScene(Scene scene)
    {
        foreach (var s in _scenes.ToArray()) if (s != scene) s.Shutdown();
        _scenes.Clear(); _scenes.Add(scene);
        ApplyViewport();
    }

    /// <summary>Adds a scene on top of the stack (it will be updated and drawn after the existing ones).</summary>
    public void AddScene(Scene scene)
    {
        if (!_scenes.Contains(scene)) _scenes.Add(scene);
        ApplyViewport();
    }

    /// <summary>Draw/update this scene after (above) all others.</summary>
    public void MoveToTop(Scene scene) { if (_scenes.Remove(scene)) _scenes.Add(scene); }
    public void MoveToBottom(Scene scene) { if (_scenes.Remove(scene)) _scenes.Insert(0, scene); }

    public void RemoveScene(Scene scene)
    {
        if (_scenes.Remove(scene)) scene.Shutdown();
    }

    /// <summary>Hot-reload helper: shut down <paramref name="old"/> scenes and make <paramref name="primary"/> the bottom of the stack.
    /// Scenes added while the new game was loading stay in place.</summary>
    public void ReplaceScenes(IEnumerable<Scene> old, Scene primary)
    {
        foreach (var s in old) { _scenes.Remove(s); s.Shutdown(); }
        if (!_scenes.Contains(primary)) _scenes.Insert(0, primary);
        ApplyViewport();
    }

    void ApplyViewport()
    {
        foreach (var s in _scenes) s.GetSystem<RenderSystem>()?.SetViewport(Config.Width, Config.Height);
    }

    protected virtual void Initialize() { }
    protected virtual void OnUpdate(float dt) { }
    protected virtual void OnShutdown() { }

    public void Quit() => IsRunning = false;

    public void Run()
    {
        Log.Info($"{AphelionVersion.Full} starting ({Renderer.Name})");
        Renderer.Initialize(Config);
        Aphelion.Audio.Sound.Backend.Initialize();
        ApplyViewport();
        Initialize();
        IsRunning = true;
        var sw = Stopwatch.StartNew();
        double last = 0;

        while (IsRunning && Renderer.IsRunning)
        {
            double now = sw.Elapsed.TotalSeconds;
            float dt = Config.FixedFrameDeltaOverride > 0 ? Config.FixedFrameDeltaOverride : (float)(now - last);
            last = now;
            Step(dt);
            if (Config.MaxFrames > 0 && Time.FrameCount >= Config.MaxFrames) break;
        }

        OnShutdown();
        foreach (var s in _scenes.ToArray()) s.Shutdown();
        Renderer.Shutdown();
        Aphelion.Audio.Sound.Backend.Dispose();
        IsRunning = false;
    }

    /// <summary>Advance exactly one frame. Public so tests / tools can drive the loop manually.</summary>
    public void Step(float dt)
    {
        dt = Math.Min(dt, Config.MaxFrameDelta);
        Time.UnscaledDeltaTime = dt;
        dt *= TimeScale;                         // everything below runs on scaled time (0 = paused)
        Time.DeltaTime = dt;
        Time.TotalTime += dt;
        Time.FixedDeltaTime = Config.FixedDelta;
        Time.FrameCount++;

        Renderer.PumpEvents();
        var vp = Renderer.ViewportSize;
        var scenes = _scenes.ToArray();

        // Only the top-most visible scene draws the debug overlay.
        Scene? topVisible = null;
        foreach (var s in scenes) { s.GetSystem<RenderSystem>()?.SetViewport(vp.Width, vp.Height); if (s.Visible) topVisible = s; }
        foreach (var s in scenes) { var rs = s.GetSystem<RenderSystem>(); if (rs != null) rs.DrawOverlay = s == topVisible; }

        try
        {
            _accumulator += dt;
            while (_accumulator >= Config.FixedDelta)
            {
                foreach (var s in scenes) if (!s.Paused) s.FixedStep(Config.FixedDelta);
                _accumulator -= Config.FixedDelta;
            }

            OnUpdate(dt);
            foreach (var s in scenes) if (!s.Paused) s.Tick(dt);
        }
        catch (Exception ex) when (ExceptionHandler != null)
        {
            _accumulator = 0;
            ExceptionHandler(ex);
        }

        foreach (var s in scenes)
        {
            if (!s.Visible) continue;
            var rs = s.GetSystem<RenderSystem>();
            if (rs == null) continue;
            Renderer.Render(rs.Frame);
            foreach (var extra in rs.ExtraFrames) Renderer.Render(extra);
        }
        Renderer.Present();
    }
}
