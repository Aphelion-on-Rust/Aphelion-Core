using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Audio;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Aphelion.Tweening;

namespace Aphelion.Scenes;

// ====================================================================================== input
/// <summary>The mouse/touch pointer. Coordinates are game pixels, origin top-left, Y down.</summary>
public sealed class Pointer
{
    /// <summary>Position inside the camera view (screen space).</summary>
    public float X, Y;
    /// <summary>Position in the world (camera scroll applied).</summary>
    public float WorldX, WorldY;
    public bool IsDown, JustDown, JustUp;
    public float WheelDelta;
    public Vector2 Position => new(X, Y);
}

/// <summary>A keyboard key you can poll: <c>if (space.IsDown) ...</c>.</summary>
public sealed class KeyObj
{
    public Key Key { get; }
    public KeyObj(Key key) { Key = key; }
    public bool IsDown => Aphelion.Input.IsKeyDown(Key);
    public bool IsUp => !IsDown;
    /// <summary>True only on the frame the key went down.</summary>
    public bool JustDown => Aphelion.Input.WasKeyPressed(Key);
    public bool JustUp => Aphelion.Input.WasKeyReleased(Key);
}

public sealed class CursorKeys
{
    public KeyObj Up { get; } = new(Key.Up);
    public KeyObj Down { get; } = new(Key.Down);
    public KeyObj Left { get; } = new(Key.Left);
    public KeyObj Right { get; } = new(Key.Right);
    public KeyObj Space { get; } = new(Key.Space);
    public KeyObj Shift { get; } = new(Key.ShiftLeft);
}

public sealed class KeyboardPlugin
{
    readonly List<(Key key, bool down, Action cb)> _listeners = new();

    public CursorKeys CreateCursorKeys() => new();
    public KeyObj AddKey(Key key) => new(key);

    /// <summary>Phaser-style names: <c>"SPACE"</c>, <c>"W"</c>, <c>"LEFT"</c>, <c>"ENTER"</c>, <c>"ESC"</c>, <c>"SHIFT"</c>, <c>"ONE"</c>…</summary>
    public KeyObj AddKey(string name) => new(ParseKey(name));

    /// <summary>Comma-separated: <c>AddKeys("W,A,S,D")</c> returns a dictionary keyed by the names you gave.</summary>
    public Dictionary<string, KeyObj> AddKeys(string names)
    {
        var d = new Dictionary<string, KeyObj>();
        foreach (var n in names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) d[n] = AddKey(n);
        return d;
    }

    /// <summary>Events like <c>"keydown-SPACE"</c> / <c>"keyup-W"</c>.</summary>
    public KeyboardPlugin On(string eventName, Action callback)
    {
        var parts = eventName.Split('-', 2);
        if (parts.Length != 2) throw new ArgumentException("Use 'keydown-KEY' or 'keyup-KEY'.");
        _listeners.Add((ParseKey(parts[1]), parts[0].Equals("keydown", StringComparison.OrdinalIgnoreCase), callback));
        return this;
    }

    /// <summary>Text typed this frame (respects keyboard layout).</summary>
    public string TypedText => Aphelion.Input.TypedText;

    internal void Update()
    {
        foreach (var (key, down, cb) in _listeners.ToArray())
            if (down ? Aphelion.Input.WasKeyPressed(key) : Aphelion.Input.WasKeyReleased(key)) cb();
    }

    internal static Key ParseKey(string name)
    {
        switch (name.Trim().ToUpperInvariant())
        {
            case "SPACE": return Key.Space;
            case "ESC": case "ESCAPE": return Key.Escape;
            case "ENTER": case "RETURN": return Key.Enter;
            case "SHIFT": return Key.ShiftLeft;
            case "CTRL": case "CONTROL": return Key.ControlLeft;
            case "ALT": return Key.AltLeft;
            case "ZERO": return Key.Number0; case "ONE": return Key.Number1; case "TWO": return Key.Number2;
            case "THREE": return Key.Number3; case "FOUR": return Key.Number4; case "FIVE": return Key.Number5;
            case "SIX": return Key.Number6; case "SEVEN": return Key.Number7; case "EIGHT": return Key.Number8; case "NINE": return Key.Number9;
        }
        if (Enum.TryParse<Key>(name, true, out var k)) return k;
        throw new ArgumentException($"Unknown key '{name}'.");
    }
}

public sealed class GamepadPlugin
{
    public bool Connected => Aphelion.Input.GamepadConnected;
    public bool IsDown(GamepadButton b) => Aphelion.Input.IsButtonDown(b);
    public bool JustDown(GamepadButton b) => Aphelion.Input.WasButtonPressed(b);
    /// <summary>Left stick, Phaser convention: +Y is down.</summary>
    public Vector2 LeftStick => new(Aphelion.Input.Axis(GamepadAxis.LeftX), -Aphelion.Input.Axis(GamepadAxis.LeftY));
    public Vector2 RightStick => new(Aphelion.Input.Axis(GamepadAxis.RightX), -Aphelion.Input.Axis(GamepadAxis.RightY));
}

/// <summary>Phaser's <c>this.input</c>: keyboard, pointer, gamepad and interactive game objects.</summary>
public sealed class InputPlugin
{
    readonly GameScene _scene;
    readonly List<(string name, Action<Pointer> cb)> _handlers = new();
    GameObject? _hover;

    public KeyboardPlugin Keyboard { get; } = new();
    public GamepadPlugin Gamepad { get; } = new();
    public Pointer ActivePointer { get; } = new();
    public event Action<Pointer>? PointerDown, PointerUp, PointerMove;
    /// <summary>Drag events for objects marked with <c>SetDraggable()</c>: pointer, object (and new X/Y while dragging).</summary>
    public event Action<Pointer, GameObject>? DragStart, DragEnd;
    public event Action<Pointer, GameObject, float, float>? Drag;
    GameObject? _drag;
    float _dragDX, _dragDY;

    internal InputPlugin(GameScene scene) { _scene = scene; }

    /// <summary><c>"pointerdown" | "pointerup" | "pointermove"</c>.</summary>
    public InputPlugin On(string eventName, Action<Pointer> callback) { _handlers.Add((eventName.ToLowerInvariant(), callback)); return this; }

    internal void Update()
    {
        var rs = _scene.World.GetSystem<RenderSystem>();
        var cam = _scene.Cameras.Main;
        var p = ActivePointer;
        var oldX = p.X; var oldY = p.Y;
        if (rs != null)
        {
            var vp = new Vector2(rs.ViewportWidth, rs.ViewportHeight);
            var world = cam.Engine.ScreenToWorld(Aphelion.Input.MousePosition, vp);
            p.WorldX = world.X; p.WorldY = -world.Y;
            p.X = (p.WorldX - cam.ScrollX) * cam.Zoom;
            p.Y = (p.WorldY - cam.ScrollY) * cam.Zoom;
        }
        p.IsDown = Aphelion.Input.IsMouseDown(0);
        p.JustDown = Aphelion.Input.WasMousePressed(0);
        p.JustUp = Aphelion.Input.State.WasMouseReleased(0);
        p.WheelDelta = Aphelion.Input.Scroll;

        Keyboard.Update();

        // interactive objects (top-most under the pointer wins)
        GameObject? hit = null;
        foreach (var go in _scene.Objects)
        {
            if (!go.Interactive || !go.Active || !go.Visible || !go.Contains(p.WorldX, p.WorldY)) continue;
            if (hit == null || go.Depth > hit.Depth || (go.Depth == hit.Depth && go.CreationIndex > hit.CreationIndex)) hit = go;
        }
        if (hit != _hover)
        {
            _hover?.RaisePointer("out", p);
            hit?.RaisePointer("over", p);
            _hover = hit;
        }
        if (p.JustDown)
        {
            hit?.RaisePointer("down", p); Fire("pointerdown", PointerDown);
            if (hit != null && hit.Draggable)
            {
                _drag = hit; _dragDX = hit.WorldX - p.WorldX; _dragDY = hit.WorldY - p.WorldY;
                hit.RaiseDrag("start", p, hit.WorldX, hit.WorldY); DragStart?.Invoke(p, hit);
            }
        }
        if (_drag != null)
        {
            if (_drag.Entity.IsDestroyed) _drag = null;
            else if (p.IsDown)
            {
                float nx = p.WorldX + _dragDX, ny = p.WorldY + _dragDY;
                if (nx != _drag.WorldX || ny != _drag.WorldY)
                {
                    _drag.SetWorldPosition(nx, ny);
                    _drag.RaiseDrag("drag", p, nx, ny); Drag?.Invoke(p, _drag, nx, ny);
                }
            }
            else { _drag.RaiseDrag("end", p, _drag.WorldX, _drag.WorldY); DragEnd?.Invoke(p, _drag); _drag = null; }
        }
        if (p.JustUp) { hit?.RaisePointer("up", p); Fire("pointerup", PointerUp); }
        if (p.X != oldX || p.Y != oldY) Fire("pointermove", PointerMove);
    }

    void Fire(string name, Action<Pointer>? ev)
    {
        ev?.Invoke(ActivePointer);
        foreach (var (n, cb) in _handlers.ToArray()) if (n == name) cb(ActivePointer);
    }
}

// ====================================================================================== cameras
/// <summary>
/// Phaser-style camera. <see cref="ScrollX"/>/<see cref="ScrollY"/> are the world position (pixels, Y down) of the TOP-LEFT of the view.
/// </summary>
public sealed class PhaserCamera
{
    readonly GameScene _scene;
    readonly Material _fade = PostFx.Fade(Color.Black, 0f);
    bool _fadeAttached;
    float _zoom = 1f;
    GameObject? _target;
    float _lerpX = 1f, _lerpY = 1f, _offX, _offY;
    (float x, float y, float w, float h)? _bounds;
    float _shakeTime, _shakeDuration, _shakeIntensity;
    readonly Random _rng = new(11);
    readonly int _gameW, _gameH;

    public Camera Engine { get; }
    public string Name { get; internal set; } = "main";
    internal int IgnoreLayer = 30;
    public float ScrollX { get; set; }
    public float ScrollY { get; set; }
    public bool RoundPixels { get; set; }
    public event Action? FadeInComplete, FadeOutComplete, ShakeComplete;

    internal PhaserCamera(GameScene scene, Camera engine, int gameW, int gameH)
    {
        _scene = scene; Engine = engine; _gameW = gameW; _gameH = gameH;
        engine.OrthographicSize = gameH * 0.5f;
        engine.NearClip = 0.1f; engine.FarClip = 5000f;
    }

    public float Zoom { get => _zoom; set { _zoom = MathF.Max(0.01f, value); Engine.OrthographicSize = _gameH / _zoom * 0.5f; } }
    /// <summary>Visible size in world pixels.</summary>
    public float Width => Engine.OrthographicSize * 2f * Engine.Aspect;
    public float Height => Engine.OrthographicSize * 2f;
    public float CenterX => ScrollX + Width * 0.5f;
    public float CenterY => ScrollY + Height * 0.5f;

    /// <summary>Fills this camera's area with a color before drawing (extra cameras are transparent until you set one).</summary>
    public PhaserCamera SetBackgroundColor(string css) { Engine.ClearColor = Colors.Parse(css); Engine.ClearEnabled = true; return this; }
    public PhaserCamera SetBackgroundColor(Color c) { Engine.ClearColor = c; Engine.ClearEnabled = true; return this; }

    /// <summary>
    /// Hide objects from THIS camera only (e.g. keep the HUD out of a minimap). An object can be ignored by one camera at a time;
    /// containers and tilemap layers hide their children too.
    /// </summary>
    public PhaserCamera Ignore(params GameObject[] objects)
    {
        foreach (var go in objects) SetLayer(go.Entity);
        return this;
    }
    void SetLayer(Entity e) { e.Layer = IgnoreLayer; foreach (var c in e.Transform.Children) SetLayer(c.Entity); }
    public PhaserCamera SetZoom(float zoom) { Zoom = zoom; return this; }
    public PhaserCamera SetScroll(float x, float y) { ScrollX = x; ScrollY = y; _target = null; return this; }
    public PhaserCamera CenterOn(float x, float y) { ScrollX = x - Width * 0.5f; ScrollY = y - Height * 0.5f; return this; }
    public PhaserCamera SetBounds(float x, float y, float width, float height) { _bounds = (x, y, width, height); return this; }
    public PhaserCamera RemoveBounds() { _bounds = null; return this; }

    /// <summary>Follow a game object. <paramref name="lerpX"/>/<paramref name="lerpY"/> (0..1) smooth the motion; 1 = rigid.</summary>
    public PhaserCamera StartFollow(GameObject target, bool roundPixels = false, float lerpX = 1f, float lerpY = 1f, float offsetX = 0f, float offsetY = 0f)
    {
        _target = target; RoundPixels = roundPixels; _lerpX = lerpX; _lerpY = lerpY; _offX = offsetX; _offY = offsetY;
        return this;
    }
    public PhaserCamera StopFollow() { _target = null; return this; }

    public PhaserCamera Shake(float durationMs = 100f, float intensity = 0.05f, Action? onComplete = null)
    {
        _shakeTime = _shakeDuration = durationMs / 1000f; _shakeIntensity = intensity;
        if (onComplete != null) { void h() { ShakeComplete -= h; onComplete(); } ShakeComplete += h; }
        return this;
    }

    void AttachFade() { if (_fadeAttached) return; Engine.PostEffects.Add(_fade); _fadeAttached = true; }

    void RunFade(float from, float to, float ms, uint rgb, Action? done, bool isIn)
    {
        AttachFade();
        _fade.SetColor("uColor", Colors.FromHex(rgb));
        _fade.SetFloat("uAmount", from);
        _scene.Tweens.Add(new TweenConfig
        {
            Duration = ms, Ease = Ease.Linear,
            OnUpdate = p => _fade.SetFloat("uAmount", MathUtil.Lerp(from, to, p)),
            OnComplete = () => { if (isIn) FadeInComplete?.Invoke(); else FadeOutComplete?.Invoke(); done?.Invoke(); }
        });
    }

    /// <summary>Fade the screen TO a color (e.g. black) over <paramref name="durationMs"/>.</summary>
    public PhaserCamera FadeOut(float durationMs = 1000f, uint rgb = 0x000000, Action? onComplete = null) { RunFade(0f, 1f, durationMs, rgb, onComplete, false); return this; }
    public PhaserCamera Fade(float durationMs = 1000f, uint rgb = 0x000000, Action? onComplete = null) => FadeOut(durationMs, rgb, onComplete);
    /// <summary>Fade FROM a color back to the scene.</summary>
    public PhaserCamera FadeIn(float durationMs = 1000f, uint rgb = 0x000000, Action? onComplete = null) { RunFade(1f, 0f, durationMs, rgb, onComplete, true); return this; }
    public PhaserCamera Flash(float durationMs = 250f, uint rgb = 0xFFFFFF) => FadeIn(durationMs, rgb);

    internal void Update(float dt)
    {
        float w = Width, h = Height;
        if (_target != null && !_target.Entity.IsDestroyed)
        {
            float gx = _target.X + _offX - w * 0.5f, gy = _target.Y + _offY - h * 0.5f;
            float kx = _lerpX >= 1f ? 1f : 1f - MathF.Pow(1f - _lerpX, dt * 60f);
            float ky = _lerpY >= 1f ? 1f : 1f - MathF.Pow(1f - _lerpY, dt * 60f);
            ScrollX += (gx - ScrollX) * kx;
            ScrollY += (gy - ScrollY) * ky;
        }
        if (_bounds.HasValue)
        {
            var b = _bounds.Value;
            ScrollX = w >= b.w ? b.x + (b.w - w) * 0.5f : MathUtil.Clamp(ScrollX, b.x, b.x + b.w - w);
            ScrollY = h >= b.h ? b.y + (b.h - h) * 0.5f : MathUtil.Clamp(ScrollY, b.y, b.y + b.h - h);
        }
        float sx = ScrollX, sy = ScrollY;
        if (RoundPixels) { sx = MathF.Round(sx * _zoom) / _zoom; sy = MathF.Round(sy * _zoom) / _zoom; }
        float ox = 0f, oy = 0f;
        if (_shakeTime > 0f)
        {
            _shakeTime -= dt;
            float f = MathF.Max(0f, _shakeTime / MathF.Max(_shakeDuration, 1e-4f)) * _shakeIntensity;
            ox = ((float)_rng.NextDouble() * 2f - 1f) * f * _gameW * 0.1f;
            oy = ((float)_rng.NextDouble() * 2f - 1f) * f * _gameH * 0.1f;
            if (_shakeTime <= 0f) ShakeComplete?.Invoke();
        }
        var p = Engine.Transform.WorldPosition;
        Engine.Transform.WorldPosition = new Vector3(sx + w * 0.5f + ox, -(sy + h * 0.5f) + oy, p.Z);
    }
}

/// <summary>Updates the cameras right before rendering so followed objects never lag a frame behind.</summary>
internal sealed class CameraSystem : ISceneSystem
{
    readonly CameraManager _cams;
    public CameraSystem(CameraManager cams) { _cams = cams; }
    public int Order => 990;
    public void Initialize(Scene scene) { }
    public void FixedUpdate(float fixedDt) { }
    public void Update(float dt) => _cams.UpdateAll(dt);
    public void Shutdown() { }
}

/// <summary>Phaser's <c>this.cameras</c>: the main camera plus any number of extra cameras (minimaps, split screen).</summary>
public sealed class CameraManager
{
    readonly GameScene _scene;
    readonly GameOptions _options;
    readonly List<PhaserCamera> _all = new();
    int _nextLayer = 1;

    public PhaserCamera Main { get; }
    public IReadOnlyList<PhaserCamera> All => _all;

    internal CameraManager(GameScene scene, GameOptions options)
    {
        _scene = scene; _options = options;
        var e = scene.World.CreateEntity("Camera", new Vector3(options.Width * 0.5f, -options.Height * 0.5f, 1000f));
        var cam = e.AddComponent<Camera>();
        cam.Projection = ProjectionMode.Orthographic;
        cam.ClearColor = Colors.Parse(options.BackgroundColor);
        cam.Aspect = options.Width / (float)options.Height;   // correct from the very first frame
        cam.CullingMask = ~(1u << 30);
        scene.World.MainCamera = cam;
        Main = new PhaserCamera(scene, cam, options.Width, options.Height) { Name = "main" };
        _all.Add(Main);
        scene.World.AddSystem(new CameraSystem(this));
    }

    /// <summary>
    /// Adds a camera that draws into a rectangle of the screen (game pixels, origin top-left, Y down), e.g. a minimap:
    /// <c>var mini = Cameras.Add(600, 0, 200, 150).SetZoom(0.2f).SetBackgroundColor("#000000");</c>
    /// Use <see cref="PhaserCamera.Ignore"/> on the camera that should NOT draw something.
    /// </summary>
    public PhaserCamera Add(float x, float y, float width, float height, string? name = null)
    {
        if (_nextLayer >= 30) throw new InvalidOperationException("At most 29 extra cameras are supported.");
        int layer = _nextLayer++;
        var e = _scene.World.CreateEntity("Camera:" + (name ?? layer.ToString()), new Vector3(width * 0.5f, -height * 0.5f, 1000f));
        var cam = e.AddComponent<Camera>();
        cam.Projection = ProjectionMode.Orthographic;
        cam.ClearEnabled = false;                           // transparent until SetBackgroundColor
        cam.CullingMask = ~(1u << layer);
        cam.ViewportRect = new Vector4(x / _options.Width, 1f - (y + height) / _options.Height, width / _options.Width, height / _options.Height);
        var pc = new PhaserCamera(_scene, cam, (int)width, (int)height) { Name = name ?? "camera" + layer, IgnoreLayer = layer };
        _all.Add(pc);
        return pc;
    }

    public PhaserCamera? Get(string name) { foreach (var c in _all) if (c.Name == name) return c; return null; }

    public void Remove(PhaserCamera camera)
    {
        if (camera == Main) throw new InvalidOperationException("The main camera cannot be removed.");
        if (_all.Remove(camera)) { camera.Engine.Enabled = false; camera.Engine.Entity.Destroy(); }
    }

    internal void UpdateAll(float dt) { foreach (var c in _all.ToArray()) c.Update(dt); }
}

// ====================================================================================== tweens + time
/// <summary>Phaser-style tween description. Set only the properties you want to animate (the value is where it ends up).</summary>
public sealed class TweenConfig
{
    /// <summary>A <see cref="GameObject"/>, a <see cref="Group"/>, or any IEnumerable of game objects.</summary>
    public object? Targets { get; set; }
    public float? X { get; set; }
    public float? Y { get; set; }
    public float? Alpha { get; set; }
    public float? Scale { get; set; }
    public float? ScaleX { get; set; }
    public float? ScaleY { get; set; }
    /// <summary>Degrees, clockwise.</summary>
    public float? Angle { get; set; }
    public float? Depth { get; set; }
    /// <summary>Milliseconds.</summary>
    public float Duration { get; set; } = 1000f;
    public float Delay { get; set; }
    public Ease Ease { get; set; } = Ease.Linear;
    public bool Yoyo { get; set; }
    /// <summary>0 = once, N = N more times, -1 = forever.</summary>
    public int Repeat { get; set; }
    public Action? OnStart { get; set; }
    /// <summary>Called every frame with eased progress 0..1.</summary>
    public Action<float>? OnUpdate { get; set; }
    public Action? OnComplete { get; set; }
}

public sealed class TweenHandle
{
    internal Tween? Inner;
    public bool IsPlaying => Inner != null && !Inner.IsFinished;
    public void Stop() => Inner?.Cancel();
}

/// <summary>Phaser's <c>this.tweens</c>.</summary>
public sealed class TweenManager
{
    readonly GameScene _scene;
    internal TweenManager(GameScene scene) { _scene = scene; }

    sealed class Start { public GameObject Go = null!; public float X, Y, Alpha, SX, SY, Angle, Depth; }

    static IEnumerable<GameObject> Resolve(object? targets)
    {
        switch (targets)
        {
            case null: yield break;
            case GameObject g: yield return g; break;
            case Group grp: foreach (var c in grp.Children) yield return c; break;
            case IEnumerable<GameObject> list: foreach (var c in list) yield return c; break;
        }
    }

    public TweenHandle Add(TweenConfig cfg)
    {
        var targets = new List<GameObject>(Resolve(cfg.Targets));
        var starts = new List<Start>();
        bool started = false;
        var system = _scene.World.GetSystem<TweenSystem>()!;

        void Begin()
        {
            started = true;
            foreach (var g in targets)
                starts.Add(new Start { Go = g, X = g.X, Y = g.Y, Alpha = g.Alpha, SX = g.ScaleX, SY = g.ScaleY, Angle = g.Angle, Depth = g.Depth });
            cfg.OnStart?.Invoke();
        }

        void Apply(float p)
        {
            if (!started) Begin();
            foreach (var s in starts)
            {
                var g = s.Go;
                if (g.Entity.IsDestroyed) continue;
                if (cfg.X.HasValue) g.X = MathUtil.Lerp(s.X, cfg.X.Value, p);
                if (cfg.Y.HasValue) g.Y = MathUtil.Lerp(s.Y, cfg.Y.Value, p);
                if (cfg.Alpha.HasValue) g.Alpha = MathUtil.Lerp(s.Alpha, cfg.Alpha.Value, p);
                if (cfg.Scale.HasValue) { g.ScaleX = MathUtil.Lerp(s.SX, cfg.Scale.Value, p); g.ScaleY = MathUtil.Lerp(s.SY, cfg.Scale.Value, p); }
                if (cfg.ScaleX.HasValue) g.ScaleX = MathUtil.Lerp(s.SX, cfg.ScaleX.Value, p);
                if (cfg.ScaleY.HasValue) g.ScaleY = MathUtil.Lerp(s.SY, cfg.ScaleY.Value, p);
                if (cfg.Angle.HasValue) g.Angle = MathUtil.Lerp(s.Angle, cfg.Angle.Value, p);
                if (cfg.Depth.HasValue) g.Depth = MathUtil.Lerp(s.Depth, cfg.Depth.Value, p);
            }
            cfg.OnUpdate?.Invoke(p);
        }

        // The engine tween already applies the ease; pass linear progress through our own Apply.
        var t = system.Value(MathF.Max(cfg.Duration, 1f) / 1000f, Apply, cfg.Ease);
        t.Delay = cfg.Delay / 1000f;
        // Phaser: yoyo goes there AND back per cycle; repeat counts whole cycles.
        int repeat = cfg.Repeat < 0 ? -1 : (cfg.Yoyo ? (cfg.Repeat + 1) * 2 - 1 : cfg.Repeat);
        t.Repeat = repeat; t.Yoyo = cfg.Yoyo;
        if (cfg.OnComplete != null) t.OnComplete(cfg.OnComplete);
        return new TweenHandle { Inner = t };
    }

    /// <summary>Animate a plain number: <c>AddCounter(0, 100, 2000, v =&gt; bar.Fill = v)</c>.</summary>
    public TweenHandle AddCounter(float from, float to, float durationMs, Action<float> onUpdate, Ease ease = Ease.Linear, Action? onComplete = null)
    {
        var t = _scene.World.GetSystem<TweenSystem>()!.Value(MathF.Max(durationMs, 1f) / 1000f, p => onUpdate(MathUtil.Lerp(from, to, p)), ease);
        if (onComplete != null) t.OnComplete(onComplete);
        return new TweenHandle { Inner = t };
    }
}

public sealed class TimerConfig
{
    /// <summary>Milliseconds.</summary>
    public float Delay { get; set; } = 1000f;
    public Action? Callback { get; set; }
    public bool Loop { get; set; }
    /// <summary>Extra repeats after the first call (ignored if <see cref="Loop"/>).</summary>
    public int Repeat { get; set; }
    public bool Paused { get; set; }
    public float StartAt { get; set; }
}

public sealed class TimerEvent
{
    internal float Elapsed;
    internal bool Removed;
    internal TimerConfig Config;
    internal int Fired;
    internal TimerEvent(TimerConfig c) { Config = c; Elapsed = c.StartAt / 1000f; }
    public bool Paused { get => Config.Paused; set => Config.Paused = value; }
    public int RepeatCount => Config.Loop ? -1 : Config.Repeat - (Fired - 1);
    public void Remove() => Removed = true;
}

/// <summary>Phaser's <c>this.time</c>: delayed calls and repeating timers (scaled game time).</summary>
public sealed class TimeManager
{
    readonly List<TimerEvent> _events = new();
    readonly GameScene _scene;
    internal TimeManager(GameScene scene) { _scene = scene; }

    /// <summary>Pauses this scene's timers and delayed calls (they resume where they stopped).</summary>
    public bool Paused { get; set; }

    /// <summary>Milliseconds since the game started.</summary>
    public float Now => (float)(_scene.Game.Time.TotalTime * 1000.0);

    public TimerEvent DelayedCall(float delayMs, Action callback) => AddEvent(new TimerConfig { Delay = delayMs, Callback = callback });

    public TimerEvent AddEvent(TimerConfig config)
    {
        var e = new TimerEvent(config);
        _events.Add(e);
        return e;
    }

    public void RemoveAllEvents() { foreach (var e in _events) e.Removed = true; _events.Clear(); }

    internal void Update(float dt)
    {
        if (Paused) return;
        for (int i = _events.Count - 1; i >= 0; i--)
        {
            var e = _events[i];
            if (e.Removed) { _events.RemoveAt(i); continue; }
            if (e.Config.Paused) continue;
            e.Elapsed += dt;
            float delay = MathF.Max(e.Config.Delay, 1f) / 1000f;
            while (e.Elapsed >= delay && !e.Removed)
            {
                e.Elapsed -= delay; e.Fired++;
                e.Config.Callback?.Invoke();
                if (!e.Config.Loop && e.Fired > e.Config.Repeat) { e.Removed = true; break; }
            }
        }
    }
}

// ====================================================================================== animations
public readonly record struct AnimFrame(string Key, int Frame);

public sealed class AnimConfig
{
    public string Key { get; set; } = "";
    public List<AnimFrame> Frames { get; set; } = new();
    public float FrameRate { get; set; } = 24f;
    /// <summary>0 = play once, N = N extra times, -1 = forever.</summary>
    public int Repeat { get; set; }
    public bool Yoyo { get; set; }
}

public sealed class Animation
{
    public string Key { get; }
    public IReadOnlyList<AnimFrame> Frames { get; }
    public float FrameRate { get; }
    public int Repeat { get; }
    public bool Yoyo { get; }
    internal Animation(AnimConfig c) { Key = c.Key; Frames = c.Frames.ToArray(); FrameRate = c.FrameRate; Repeat = c.Repeat; Yoyo = c.Yoyo; }
}

/// <summary>Phaser's <c>this.anims</c> (shared by all scenes).</summary>
public sealed class AnimationManager
{
    readonly Dictionary<string, Animation> _anims = new();
    readonly GameCache _cache;
    internal AnimationManager(GameCache cache) { _cache = cache; }

    public Animation Create(AnimConfig config)
    {
        if (config.Frames.Count == 0) throw new ArgumentException($"Animation '{config.Key}' needs at least one frame.");
        var a = new Animation(config);
        _anims[config.Key] = a;
        return a;
    }

    public Animation Create(string key, IEnumerable<AnimFrame> frames, float frameRate = 24f, int repeat = 0, bool yoyo = false) =>
        Create(new AnimConfig { Key = key, Frames = new List<AnimFrame>(frames), FrameRate = frameRate, Repeat = repeat, Yoyo = yoyo });

    /// <summary>Frames <paramref name="start"/>..<paramref name="end"/> (inclusive) of a sprite sheet; reversed if end &lt; start.</summary>
    public List<AnimFrame> GenerateFrameNumbers(string textureKey, int start, int end)
    {
        var list = new List<AnimFrame>();
        int step = end >= start ? 1 : -1;
        for (int i = start; i != end + step; i += step) list.Add(new AnimFrame(textureKey, i));
        return list;
    }

    public List<AnimFrame> GenerateFrameNumbers(string textureKey, params int[] frames)
    {
        var list = new List<AnimFrame>();
        foreach (var f in frames) list.Add(new AnimFrame(textureKey, f));
        return list;
    }

    /// <summary>Atlas frames named <c>prefix + number + suffix</c> (e.g. <c>"run_0".."run_5"</c>); <paramref name="zeroPad"/> pads numbers with zeros.</summary>
    public List<AnimFrame> GenerateFrameNames(string textureKey, string prefix, int start, int end, int zeroPad = 0, string suffix = "")
    {
        var texture = _cache.Textures.Get(textureKey);
        var list = new List<AnimFrame>();
        int step = end >= start ? 1 : -1;
        for (int i = start; i != end + step; i += step)
            list.Add(new AnimFrame(texture.Key, texture.IndexOf(prefix + i.ToString().PadLeft(zeroPad, '0') + suffix)));
        return list;
    }

    public bool Exists(string key) => _anims.ContainsKey(key);
    public Animation? Get(string key) => _anims.TryGetValue(key, out var a) ? a : null;
    public void Remove(string key) => _anims.Remove(key);
}

/// <summary>Per-sprite animation player (<c>sprite.Anims</c>).</summary>
public sealed class AnimationState
{
    readonly Sprite _owner;
    int[] _sequence = Array.Empty<int>();
    float _time, _passDuration;
    int _passesLeft;
    int _shown = -1;

    public Animation? Current { get; private set; }
    public string? CurrentKey => Current?.Key;
    public bool IsPlaying { get; private set; }
    public bool IsPaused { get; private set; }
    public float TimeScale { get; set; } = 1f;
    public event Action<Animation>? AnimationStart, AnimationComplete;

    internal AnimationState(Sprite owner) { _owner = owner; }

    public void Play(string key, bool ignoreIfPlaying = false)
    {
        if (ignoreIfPlaying && IsPlaying && Current?.Key == key) return;
        var anim = _owner.Scene.Anims.Get(key) ?? throw new KeyNotFoundException($"No animation named '{key}'. Create it with Anims.Create(...).");
        Current = anim;
        int n = anim.Frames.Count;
        var seq = new List<int>();
        for (int i = 0; i < n; i++) seq.Add(i);
        if (anim.Yoyo) for (int i = n - 2; i >= 1; i--) seq.Add(i);
        _sequence = seq.ToArray();
        _passDuration = _sequence.Length / MathF.Max(anim.FrameRate, 0.01f);
        _passesLeft = anim.Repeat;
        _time = 0f; _shown = -1; IsPlaying = true; IsPaused = false;
        Show(0);
        AnimationStart?.Invoke(anim);
    }

    public void Stop() { IsPlaying = false; }
    public void Pause() { IsPaused = true; }
    public void Resume() { IsPaused = false; }

    void Show(int seqIndex)
    {
        if (Current == null || seqIndex == _shown) return;
        _shown = seqIndex;
        var f = Current.Frames[_sequence[seqIndex]];
        _owner.SetFrameInternal(f.Key, f.Frame);
    }

    internal void Update(float dt)
    {
        if (!IsPlaying || IsPaused || Current == null) return;
        _time += dt * TimeScale;
        while (_time >= _passDuration)
        {
            if (_passesLeft == 0)
            {
                Show(_sequence.Length - 1);
                IsPlaying = false;
                AnimationComplete?.Invoke(Current);
                return;
            }
            if (_passesLeft > 0) _passesLeft--;
            _time -= _passDuration;
        }
        Show(Math.Min((int)(_time * Current.FrameRate), _sequence.Length - 1));
    }
}

public sealed class SpriteAnimator : Component
{
    public AnimationState? State;
    protected internal override void Update(float dt) => State?.Update(dt);
}

// ====================================================================================== sound + scale
public sealed class SoundObject
{
    readonly AudioSource _src;
    internal SoundObject(AudioSource src) { _src = src; }
    public float Volume { get => _src.Volume; set => _src.Volume = value; }
    public bool Loop { get => _src.Loop; set => _src.Loop = value; }
    /// <summary>Playback speed / pitch (1 = normal).</summary>
    public float Rate { get => _src.Pitch; set => _src.Pitch = value; }
    public bool IsPlaying => _src.IsPlaying;
    public SoundObject Play(float? volume = null, bool? loop = null)
    {
        if (volume.HasValue) _src.Volume = volume.Value;
        if (loop.HasValue) _src.Loop = loop.Value;
        _src.Play();
        return this;
    }
    public void Stop() => _src.Stop();
    public void Pause() => _src.Pause();
    public void Resume() => _src.Resume();
    public void Destroy() { _src.Stop(); _src.Entity.Destroy(); }
}

/// <summary>Phaser's <c>this.sound</c>. Audio is loaded with <c>Load.Audio</c> or <c>Cache.Audio[key] = clip</c> (e.g. from <c>Sfx</c>).</summary>
public sealed class SoundManager
{
    readonly GameScene _scene;
    readonly List<SoundObject> _sounds = new();
    internal SoundManager(GameScene scene) { _scene = scene; }

    AudioClip Clip(string key) =>
        _scene.Cache.Audio.TryGetValue(key, out var c) ? c : throw new KeyNotFoundException($"No audio '{key}' (use Load.Audio in Preload, or add it to Cache.Audio).");

    /// <summary>Create a reusable sound object (does not start playing).</summary>
    public SoundObject Add(string key, float volume = 1f, bool loop = false)
    {
        var e = _scene.World.CreateEntity("Sound:" + key);
        var src = e.AddComponent<AudioSource>();
        src.Clip = Clip(key); src.Volume = volume; src.Loop = loop;
        var s = new SoundObject(src);
        _sounds.Add(s);
        return s;
    }

    /// <summary>Fire-and-forget (or looping) playback.</summary>
    public SoundObject? Play(string key, float volume = 1f, bool loop = false)
    {
        if (!loop) { Aphelion.Audio.Sound.PlayOneShot(Clip(key), volume); return null; }
        return Add(key, volume, true).Play();
    }

    public void StopAll() { foreach (var s in _sounds) s.Stop(); }
    public bool Mute { get => Aphelion.Audio.Sound.MasterVolume <= 0f; set => Aphelion.Audio.Sound.MasterVolume = value ? 0f : 1f; }
    public float Volume { get => Aphelion.Audio.Sound.MasterVolume; set => Aphelion.Audio.Sound.MasterVolume = value; }
}

public sealed class ScaleManager
{
    readonly GameOptions _o;
    internal ScaleManager(GameOptions o) { _o = o; }
    public float Width => _o.Width;
    public float Height => _o.Height;
    public float CenterX => _o.Width * 0.5f;
    public float CenterY => _o.Height * 0.5f;
}
