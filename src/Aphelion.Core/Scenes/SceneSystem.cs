using System;
using System.Collections.Generic;
using Aphelion.Rendering;

namespace Aphelion.Scenes;

/// <summary>
/// A Phaser-style scene. Override <see cref="Init"/>, <see cref="Preload"/>, <see cref="Create"/> and <see cref="Update"/>.
/// The properties below are the equivalents of Phaser's <c>this.add</c>, <c>this.load</c>, <c>this.physics</c>, <c>this.input</c>,
/// <c>this.cameras</c>, <c>this.tweens</c>, <c>this.time</c>, <c>this.anims</c>, <c>this.sound</c>, <c>this.scene</c>, <c>this.registry</c>.
/// Everything is in pixels with the origin at the top-left and +Y pointing down.
/// </summary>
public abstract class GameScene
{
    readonly List<GameObject> _objects = new();

    internal SceneHost Host = null!;
    /// <summary>The underlying engine scene (entities, components, systems). Use it to mix in Unity-style components.</summary>
    public Aphelion.Scene World { get; private set; } = null!;
    internal ShapeAssets Shapes = null!;

    public string Key { get; }
    /// <summary>Start this scene automatically at launch (the first scene in <see cref="GameOptions.Scenes"/> always starts).</summary>
    public bool AutoStart { get; set; }
    /// <summary>The data passed to <c>Scene.Start(key, data)</c>.</summary>
    public object? StartData { get; private set; }

    public Aphelion.Game Game { get; private set; } = null!;
    public GameObjectFactory Add { get; private set; } = null!;
    public Loader Load { get; private set; } = null!;
    public ArcadePhysics Physics { get; private set; } = null!;
    public InputPlugin Input { get; private set; } = null!;
    public CameraManager Cameras { get; private set; } = null!;
    public TweenManager Tweens { get; private set; } = null!;
    public TimeManager Time { get; private set; } = null!;
    public AnimationManager Anims { get; private set; } = null!;
    public SoundManager Sound { get; private set; } = null!;
    public ScenePlugin Scene { get; private set; } = null!;
    public ScaleManager Scale { get; private set; } = null!;
    /// <summary>Shared by all scenes.</summary>
    public DataManager Registry { get; private set; } = null!;
    /// <summary>Private to this scene.</summary>
    public DataManager Data { get; private set; } = null!;
    public EventEmitter Events { get; private set; } = null!;
    public GameCache Cache { get; private set; } = null!;
    public TextureManager Textures => Cache.Textures;
    public IReadOnlyList<GameObject> Objects => _objects;

    protected GameScene(string key) { Key = key; }

    /// <summary>Runs first, with the data passed to <c>Scene.Start</c>. Reset your fields here (scene instances are reused on restart).</summary>
    public virtual void Init(object? data) { }
    /// <summary>Queue assets with <c>Load.Image / SpriteSheet / Audio</c>; they are loaded before <see cref="Create"/>.</summary>
    public virtual void Preload() { }
    public virtual void Create() { }
    /// <summary>Every frame. <paramref name="time"/> = ms since the game started, <paramref name="delta"/> = ms since the last frame.</summary>
    public virtual void Update(float time, float delta) { }

    internal void Boot(SceneHost host, Aphelion.Scene world)
    {
        Host = host; World = world; Game = host.Game; Cache = host.Cache; Registry = host.Registry; Anims = host.Anims; Shapes = host.Shapes;
        var o = host.Options;
        _objects.Clear();
        Data = new DataManager(); Events = new EventEmitter();
        Add = new GameObjectFactory(this);
        Load = new Loader(host.Cache);
        Physics = new ArcadePhysics(this, o.Physics, o.Width, o.Height);
        Input = new InputPlugin(this);
        Cameras = new CameraManager(this, o);
        Tweens = new TweenManager(this);
        Time = new TimeManager(this);
        Sound = new SoundManager(this);
        Scene = new ScenePlugin(this, host);
        Scale = new ScaleManager(o);
        if (o.Physics.Debug) _debug = Add.Graphics().SetDepth(10000);
    }

    Graphics? _debug;

    internal void Track(GameObject go) => _objects.Add(go);
    internal void Untrack(GameObject go) => _objects.Remove(go);
    internal void Prune() => _objects.RemoveAll(o => o.Entity.IsDestroyed);

    internal void RunLifecycle(object? data)
    {
        StartData = data;
        Init(data);
        Preload();
        Load.Run();
        Create();
        Events.Emit("create");
    }

    internal void InternalUpdate(float dt)
    {
        Prune();
        Input.Update();
        Time.Update(dt);
        float now = (float)(Game.Time.TotalTime * 1000.0), ms = dt * 1000f;
        Update(now, ms);
        Events.Emit("update", now, ms);
        if (_debug != null) { _debug.Clear(); Physics.DrawDebug(_debug); }
    }

    internal void ShutdownInternal()
    {
        Events?.Emit("shutdown");
        Time?.RemoveAllEvents();
        _objects.Clear();
    }
}

/// <summary>Phaser's <c>this.scene</c>: start, stop, pause and switch scenes. Transitions are applied at the end of the frame.</summary>
public sealed class ScenePlugin
{
    readonly GameScene _owner;
    readonly SceneHost _host;
    internal ScenePlugin(GameScene owner, SceneHost host) { _owner = owner; _host = host; }

    public string Key => _owner.Key;

    /// <summary>Stop THIS scene and start <paramref name="key"/> (Phaser's <c>scene.start</c>).</summary>
    public ScenePlugin Start(string key, object? data = null)
    {
        _host.Defer(() => { _host.Stop(_owner.Key); _host.Start(key, data); });
        return this;
    }

    /// <summary>Fade this scene's camera out, then switch to <paramref name="key"/> (a simple screen transition).</summary>
    public ScenePlugin Transition(string key, float durationMs = 500f, uint rgb = 0x000000, object? data = null)
    {
        _owner.Cameras.Main.FadeOut(durationMs, rgb, () => Start(key, data));
        return this;
    }

    /// <summary>Start another scene alongside this one (e.g. a HUD).</summary>
    public ScenePlugin Launch(string key, object? data = null) { _host.Defer(() => _host.Start(key, data)); return this; }

    public ScenePlugin Stop(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.Stop(k)); return this; }
    public ScenePlugin Pause(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.Pause(k)); return this; }
    public ScenePlugin Resume(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.Resume(k)); return this; }
    public ScenePlugin Sleep(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.Sleep(k)); return this; }
    public ScenePlugin Wake(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.Wake(k)); return this; }

    public ScenePlugin Restart(object? data = null)
    {
        string k = _owner.Key;
        _host.Defer(() => { _host.Stop(k); _host.Start(k, data); });
        return this;
    }

    /// <summary>Sleep this scene and start/wake/resume <paramref name="key"/>.</summary>
    public ScenePlugin Switch(string key, object? data = null)
    {
        string me = _owner.Key;
        _host.Defer(() => { _host.Sleep(me); _host.Run(key, data); });
        return this;
    }

    /// <summary>Start, resume or wake <paramref name="key"/> depending on its current state.</summary>
    public ScenePlugin Run(string key, object? data = null) { _host.Defer(() => _host.Run(key, data)); return this; }
    public ScenePlugin BringToTop(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.BringToTop(k)); return this; }
    public ScenePlugin SendToBack(string? key = null) { string k = key ?? _owner.Key; _host.Defer(() => _host.SendToBack(k)); return this; }

    public bool IsActive(string? key = null) => _host.StatusOf(key ?? _owner.Key) == SceneStatus.Running;
    public bool IsPaused(string? key = null) => _host.StatusOf(key ?? _owner.Key) == SceneStatus.Paused;
    public bool IsSleeping(string? key = null) => _host.StatusOf(key ?? _owner.Key) == SceneStatus.Sleeping;
    public GameScene Get(string key) => _host.Get(key);
}

public enum SceneStatus { Stopped, Running, Paused, Sleeping }

/// <summary>Owns the registered scenes and their lifecycle; keeps the engine's scene stack in sync.</summary>
public sealed class SceneHost : IDisposable
{
    sealed class Entry { public GameScene Scene = null!; public Aphelion.Scene? Engine; public SceneStatus Status; }

    readonly Dictionary<string, Entry> _entries = new();
    readonly Queue<Action> _pending = new();

    public Aphelion.Game Game { get; }
    public GameOptions Options { get; }
    public GameCache Cache { get; } = new();
    public DataManager Registry { get; } = new();
    public AnimationManager Anims { get; }
    internal ShapeAssets Shapes { get; } = new();

    public SceneHost(Aphelion.Game game, GameOptions options)
    {
        Game = game; Options = options; Anims = new AnimationManager(Cache);
        Cache.Textures.Filter = options.PixelArt ? FilterMode.Point : FilterMode.Bilinear;
    }

    public void Add(GameScene scene)
    {
        if (_entries.ContainsKey(scene.Key)) throw new InvalidOperationException($"A scene with key '{scene.Key}' is already registered.");
        _entries[scene.Key] = new Entry { Scene = scene };
    }

    Entry Find(string key) => _entries.TryGetValue(key, out var e) ? e : throw new KeyNotFoundException($"No scene with key '{key}'. Add it to GameOptions.Scenes.");
    public GameScene Get(string key) => Find(key).Scene;
    public SceneStatus StatusOf(string key) => _entries.TryGetValue(key, out var e) ? e.Status : SceneStatus.Stopped;

    internal void Defer(Action a) => _pending.Enqueue(a);

    /// <summary>Runs queued scene transitions (called once per frame by the scene runners).</summary>
    internal void Drain()
    {
        int guard = 0;
        while (_pending.Count > 0 && guard++ < 100) _pending.Dequeue()();
    }

    /// <summary>Starts a scene: Init, Preload, load assets, Create. If it is already running it is restarted.</summary>
    public void Start(string key, object? data = null, Aphelion.Scene? engine = null)
    {
        var e = Find(key);
        if (e.Status != SceneStatus.Stopped) Stop(key);
        // A scene launched on top of others (a HUD, a pause menu) must not clear what is below it. The primary scene
        // (passed in as `engine`) and any scene started on an empty stack do clear, like Phaser's game canvas.
        bool overlay = engine == null && Game.Scenes.Count > 0;
        var world = engine ?? Aphelion.Game.CreateDefaultScene(key);
        e.Engine = world; e.Status = SceneStatus.Running;
        e.Scene.Boot(this, world);
        if (overlay) e.Scene.Cameras.Main.Engine.ClearEnabled = false;
        world.CreateEntity("__SceneRunner").AddComponent<SceneRunner>().Owner = e.Scene;
        Game.AddScene(world);
        e.Scene.RunLifecycle(data);
    }

    public void Stop(string key)
    {
        var e = Find(key);
        if (e.Status == SceneStatus.Stopped) return;
        e.Scene.ShutdownInternal();
        if (e.Engine != null) Game.RemoveScene(e.Engine);
        e.Engine = null; e.Status = SceneStatus.Stopped;
    }

    public void Pause(string key)
    {
        var e = Find(key);
        if (e.Status != SceneStatus.Running || e.Engine == null) return;
        e.Engine.Paused = true; e.Status = SceneStatus.Paused; e.Scene.Events.Emit("pause");
    }

    public void Resume(string key)
    {
        var e = Find(key);
        if (e.Status != SceneStatus.Paused || e.Engine == null) return;
        e.Engine.Paused = false; e.Status = SceneStatus.Running; e.Scene.Events.Emit("resume");
    }

    public void Sleep(string key)
    {
        var e = Find(key);
        if ((e.Status != SceneStatus.Running && e.Status != SceneStatus.Paused) || e.Engine == null) return;
        e.Engine.Paused = true; e.Engine.Visible = false; e.Status = SceneStatus.Sleeping; e.Scene.Events.Emit("sleep");
    }

    public void Wake(string key)
    {
        var e = Find(key);
        if (e.Status != SceneStatus.Sleeping || e.Engine == null) return;
        e.Engine.Paused = false; e.Engine.Visible = true; e.Status = SceneStatus.Running; e.Scene.Events.Emit("wake");
    }

    public void Run(string key, object? data = null)
    {
        switch (StatusOf(key))
        {
            case SceneStatus.Stopped: Start(key, data); break;
            case SceneStatus.Paused: Resume(key); break;
            case SceneStatus.Sleeping: Wake(key); break;
        }
    }

    public void BringToTop(string key) { var e = Find(key); if (e.Engine != null) Game.MoveToTop(e.Engine); }
    public void SendToBack(string key) { var e = Find(key); if (e.Engine != null) Game.MoveToBottom(e.Engine); }

    public void Dispose()
    {
        foreach (var e in new List<Entry>(_entries.Values)) if (e.Status != SceneStatus.Stopped) Stop(e.Scene.Key);
        _pending.Clear();
    }
}

/// <summary>Drives a <see cref="GameScene"/>'s Update from the engine's component loop.</summary>
public sealed class SceneRunner : Component
{
    public GameScene? Owner;
    protected internal override void Update(float dt) => Owner?.InternalUpdate(dt);
    protected internal override void LateUpdate(float dt) => Owner?.Host.Drain();
}

/// <summary>
/// Phaser-style game. Subclass it once, pass your <see cref="GameOptions"/> (scenes, size, physics) to the base constructor:
/// <code>
/// public sealed class MyGame : PhaserGame
/// {
///     public MyGame() : base(new GameOptions { Width = 800, Height = 600,
///         Physics = new ArcadeOptions { Gravity = new(0, 300) },
///         Scenes = { new PlayScene() } }) { }
/// }
/// </code>
/// Run it with <c>AphelionApp.Run(new MyGame())</c> or <c>aphelion dev</c> (hot reload restarts the scenes on every save).
/// </summary>
public class PhaserGame : IGameModule, IConfiguresGame
{
    SceneHost? _host;

    public GameOptions Options { get; }
    public SceneHost? Host => _host;

    protected PhaserGame(GameOptions options)
    {
        if (options.Scenes.Count == 0) throw new ArgumentException("GameOptions.Scenes needs at least one scene.");
        Options = options;
    }

    public GameConfig CreateConfig() => new()
    {
        Title = Options.Title, Width = Options.Width, Height = Options.Height,
        Fullscreen = Options.Fullscreen, Resizable = Options.Resizable
    };

    public void Load(GameContext context)
    {
        _host = new SceneHost(context.Game, Options);
        foreach (var s in Options.Scenes) _host.Add(s);
        _host.Start(Options.Scenes[0].Key, null, context.Scene);
        for (int i = 1; i < Options.Scenes.Count; i++)
            if (Options.Scenes[i].AutoStart) _host.Start(Options.Scenes[i].Key);
    }

    public void Unload() { _host?.Dispose(); _host = null; }
}
