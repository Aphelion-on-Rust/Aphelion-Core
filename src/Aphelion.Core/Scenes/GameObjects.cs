using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Animation;
using Aphelion.Effects;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Aphelion.Text;
using Frame = Aphelion.Rendering.Sprite;

namespace Aphelion.Scenes;

/// <summary>Links an engine entity back to its Phaser-style game object (used by physics callbacks and input).</summary>
public sealed class GameObjectLink : Component
{
    public GameObject? Owner;
}

/// <summary>
/// Base of everything you can add to a scene. Phaser conventions: pixels, origin top-left, <b>Y grows downward</b>,
/// rotation/angle clockwise. Wraps an engine <see cref="Entity"/> (use <see cref="Entity"/> to add Unity-style components).
/// </summary>
public abstract class GameObject
{
    static int _creation;
    float _depth, _rotation, _alpha = 1f, _sx = 1f, _sy = 1f;
    Color _tint = Color.White;

    public GameScene Scene { get; }
    public Entity Entity { get; }
    public Dictionary<string, object?> Data { get; } = new();
    /// <summary>Arcade physics body (null unless created through <c>Physics.Add</c>).</summary>
    public ArcadeBody? Body { get; internal set; }
    public bool Interactive { get; internal set; }
    internal readonly int CreationIndex = _creation++;
    internal readonly List<Group> Groups = new();

    public event Action<Pointer>? PointerDown, PointerUp, PointerOver, PointerOut;
    internal void RaisePointer(string kind, Pointer p)
    {
        switch (kind)
        {
            case "down": PointerDown?.Invoke(p); break;
            case "up": PointerUp?.Invoke(p); break;
            case "over": PointerOver?.Invoke(p); break;
            case "out": PointerOut?.Invoke(p); break;
        }
    }

    protected GameObject(GameScene scene, string name, float x, float y)
    {
        Scene = scene;
        Entity = scene.World.CreateEntity(name);
        Entity.AddComponent<GameObjectLink>().Owner = this;
        Entity.Transform.WorldPosition = new Vector3(x, -y, CreationIndex * 0.0001f);
        scene.Track(this);
    }

    // ---- hooks for subclasses
    protected virtual void OnDepthChanged() { }
    protected virtual void OnColorChanged() { }
    protected virtual void OnVisibleChanged(bool visible) { }
    protected virtual void OnOriginChanged() { }
    protected virtual void OnTransformChanged() { }

    public string Name { get => Entity.Name; set => Entity.Name = value; }
    public bool Active { get => Entity.ActiveSelf; set => Entity.ActiveSelf = value; }
    bool _visible = true;
    public bool Visible { get => _visible; set { _visible = value; OnVisibleChanged(value); } }

    public float X
    {
        get => Entity.Transform.WorldPosition.X;
        set { var p = Entity.Transform.WorldPosition; Entity.Transform.WorldPosition = new Vector3(value, p.Y, p.Z); }
    }
    public float Y
    {
        get => -Entity.Transform.WorldPosition.Y;
        set { var p = Entity.Transform.WorldPosition; Entity.Transform.WorldPosition = new Vector3(p.X, -value, p.Z); }
    }

    /// <summary>Draw order. Higher draws on top; ties are broken by creation order.</summary>
    public float Depth { get => _depth; set { _depth = value; OnDepthChanged(); } }
    internal int OrderValue => (int)(_depth * 100f);

    /// <summary>Clockwise rotation in radians.</summary>
    public float Rotation
    {
        get => _rotation;
        set { _rotation = value; Entity.Transform.LocalRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -value); }
    }
    /// <summary>Clockwise rotation in degrees.</summary>
    public float Angle { get => Rotation * MathUtil.Rad2Deg; set => Rotation = value * MathUtil.Deg2Rad; }

    public float ScaleX { get => _sx; set { _sx = value; ApplyScale(); } }
    public float ScaleY { get => _sy; set { _sy = value; ApplyScale(); } }
    void ApplyScale() { Entity.Transform.LocalScale = new Vector3(_sx, _sy, 1f); OnTransformChanged(); }

    public float Alpha { get => _alpha; set { _alpha = value; OnColorChanged(); } }
    public Color TintColor { get => _tint; set { _tint = value; OnColorChanged(); } }
    internal Color FinalColor => _tint.WithAlpha(_tint.A * _alpha);

    float _ox = 0.5f, _oy = 0.5f;
    /// <summary>Origin in 0..1 across the object's width/height (0,0 = top-left).</summary>
    public float OriginX { get => _ox; set { _ox = value; OnOriginChanged(); } }
    public float OriginY { get => _oy; set { _oy = value; OnOriginChanged(); } }

    /// <summary>Unscaled size in pixels.</summary>
    public abstract float Width { get; }
    public abstract float Height { get; }
    public float DisplayWidth => Width * MathF.Abs(_sx);
    public float DisplayHeight => Height * MathF.Abs(_sy);

    /// <summary>Axis-aligned bounds (x, y of the top-left corner, width, height), ignoring rotation.</summary>
    public (float X, float Y, float W, float H) GetBounds() =>
        (X - OriginX * DisplayWidth, Y - OriginY * DisplayHeight, DisplayWidth, DisplayHeight);

    public bool Contains(float px, float py)
    {
        var b = GetBounds();
        return px >= b.X && px <= b.X + b.W && py >= b.Y && py <= b.Y + b.H;
    }

    public void Destroy()
    {
        foreach (var g in Groups.ToArray()) g.Remove(this);
        if (Body != null) Scene.Physics.Forget(this);
        Scene.Untrack(this);
        Entity.Destroy();
        Active = false;
    }
}

/// <summary>Fluent (chainable) API shared by all game objects: <c>sprite.SetScale(2).SetAlpha(0.5f)</c>.</summary>
public abstract class GameObject<T> : GameObject where T : GameObject<T>
{
    protected GameObject(GameScene scene, string name, float x, float y) : base(scene, name, x, y) { }
    T Self => (T)this;

    public T SetPosition(float x, float? y = null) { X = x; Y = y ?? x; return Self; }
    public T SetX(float x) { X = x; return Self; }
    public T SetY(float y) { Y = y; return Self; }
    public T SetOrigin(float x, float? y = null) { OriginX = x; OriginY = y ?? x; return Self; }
    public T SetDepth(float d) { Depth = d; return Self; }
    public T SetScale(float x, float? y = null) { ScaleX = x; ScaleY = y ?? x; return Self; }
    public T SetAlpha(float a) { Alpha = a; return Self; }
    public T SetAngle(float degrees) { Angle = degrees; return Self; }
    public T SetRotation(float radians) { Rotation = radians; return Self; }
    public T SetVisible(bool v) { Visible = v; return Self; }
    public T SetActive(bool v) { Active = v; return Self; }
    public T SetName(string n) { Name = n; return Self; }
    public T SetData(string key, object? value) { Data[key] = value; return Self; }
    public T SetTint(uint rgb) { TintColor = Colors.FromHex(rgb); return Self; }
    public T SetTint(Color c) { TintColor = c; return Self; }
    public T ClearTint() { TintColor = Color.White; return Self; }

    /// <summary>Make the object receive pointer events (<c>PointerDown</c>, <c>PointerUp</c>, <c>PointerOver</c>, <c>PointerOut</c>).</summary>
    public T SetInteractive(bool interactive = true) { Interactive = interactive; return Self; }

    /// <summary>Phaser-style subscription: <c>"pointerdown" | "pointerup" | "pointerover" | "pointerout"</c>.</summary>
    public T On(string eventName, Action<Pointer> callback)
    {
        Interactive = true;
        switch (eventName.ToLowerInvariant())
        {
            case "pointerdown": PointerDown += callback; break;
            case "pointerup": PointerUp += callback; break;
            case "pointerover": PointerOver += callback; break;
            case "pointerout": PointerOut += callback; break;
            default: throw new ArgumentException($"Unknown game object event '{eventName}'.");
        }
        return Self;
    }

    // ---- arcade physics shortcuts (need a body: create the object with Physics.Add.*)
    ArcadeBody B => Body ?? throw new InvalidOperationException(
        $"'{Name}' has no physics body. Create it with Physics.Add.Sprite(...) or call Physics.Add.Existing(obj).");

    public T SetVelocity(float x, float? y = null) { B.SetVelocity(x, y ?? x); return Self; }
    public T SetVelocityX(float x) { B.VelocityX = x; return Self; }
    public T SetVelocityY(float y) { B.VelocityY = y; return Self; }
    public T SetBounce(float x, float? y = null) { B.SetBounce(x, y ?? x); return Self; }
    public T SetCollideWorldBounds(bool value = true) { B.CollideWorldBounds = value; return Self; }
    public T SetGravity(float x, float y) { B.SetGravity(x, y); return Self; }
    public T SetGravityX(float x) { B.GravityX = x; return Self; }
    public T SetGravityY(float y) { B.GravityY = y; return Self; }
    public T SetAllowGravity(bool v) { B.AllowGravity = v; return Self; }
    public T SetImmovable(bool v = true) { B.Immovable = v; return Self; }
    public T SetDrag(float x, float? y = null) { B.SetDrag(x, y ?? x); return Self; }
    public T SetDragX(float x) { B.DragX = x; return Self; }
    public T SetMaxVelocity(float x, float? y = null) { B.SetMaxVelocity(x, y ?? x); return Self; }
    public T SetAcceleration(float x, float y) { B.SetAcceleration(x, y); return Self; }
    public T SetAccelerationX(float x) { B.AccelerationX = x; return Self; }
    public T SetMass(float m) { B.Mass = m; return Self; }
    public T SetCircle(float radius, float? offsetX = null, float? offsetY = null) { B.SetCircle(radius, offsetX, offsetY); return Self; }
    public T SetBodySize(float width, float height, bool center = true) { B.SetSize(width, height, center); return Self; }
    public T SetOffset(float x, float y) { B.SetOffset(x, y); return Self; }
    /// <summary>Re-fit a body to the object's current size/scale (important for static bodies after <c>SetScale</c>).</summary>
    public T RefreshBody() { B.Refresh(); return Self; }
    /// <summary>Phaser's <c>disableBody(disableGameObject, hideGameObject)</c>.</summary>
    public T DisableBody(bool disableGameObject = false, bool hideGameObject = false)
    {
        B.Enable = false;
        if (disableGameObject) Active = false;
        if (hideGameObject) Visible = false;
        return Self;
    }
    /// <summary>Phaser's <c>enableBody(reset, x, y, enableGameObject, showGameObject)</c>.</summary>
    public T EnableBody(bool reset = false, float x = 0, float y = 0, bool enableGameObject = false, bool showGameObject = false)
    {
        B.Enable = true;
        if (reset) B.Reset(x, y);
        if (enableGameObject) Active = true;
        if (showGameObject) Visible = true;
        return Self;
    }
}

/// <summary>An image or animated sprite (Phaser's <c>Image</c> and <c>Sprite</c> are the same class here).</summary>
public sealed class Sprite : GameObject<Sprite>
{
    readonly SpriteRenderer _sr;
    string _textureKey;
    int _frameIndex;

    public AnimationState Anims { get; }
    public string TextureKey => _textureKey;
    public int FrameIndex => _frameIndex;
    internal SpriteRenderer Renderer => _sr;

    public Sprite(GameScene scene, float x, float y, string texture, int frame = 0) : base(scene, "Sprite:" + texture, x, y)
    {
        _textureKey = texture; _frameIndex = frame;
        _sr = Entity.AddComponent<SpriteRenderer>();
        Anims = new AnimationState(this);
        Entity.AddComponent<SpriteAnimator>().State = Anims;
        ApplyFrame();
        OnOriginChanged();
    }

    void ApplyFrame() => _sr.Sprite = Scene.Textures.GetFrame(_textureKey, _frameIndex);

    public Sprite SetTexture(string key, int frame = 0) { _textureKey = key; _frameIndex = frame; ApplyFrame(); Body?.Refresh(); return this; }
    public Sprite SetFrame(int frame) { _frameIndex = frame; ApplyFrame(); return this; }
    public Sprite SetFlipX(bool flip = true) { _sr.FlipX = flip; return this; }
    public Sprite SetFlipY(bool flip = true) { _sr.FlipY = flip; return this; }
    public Sprite SetFlip(bool x, bool y) { _sr.FlipX = x; _sr.FlipY = y; return this; }
    public bool FlipX { get => _sr.FlipX; set => _sr.FlipX = value; }
    public bool FlipY { get => _sr.FlipY; set => _sr.FlipY = value; }

    /// <summary>Play an animation created with <c>Anims.Create</c>.</summary>
    public Sprite Play(string animationKey, bool ignoreIfPlaying = false) { Anims.Play(animationKey, ignoreIfPlaying); return this; }
    public Sprite Stop() { Anims.Stop(); return this; }

    public override float Width => Scene.Textures.GetFrame(_textureKey, _frameIndex).PixelSize.X;
    public override float Height => Scene.Textures.GetFrame(_textureKey, _frameIndex).PixelSize.Y;

    internal void SetFrameInternal(string key, int frame) { _textureKey = key; _frameIndex = frame; ApplyFrame(); }

    protected override void OnDepthChanged() => _sr.OrderInLayer = OrderValue;
    protected override void OnColorChanged() => _sr.Tint = FinalColor;
    protected override void OnVisibleChanged(bool visible) => _sr.Enabled = visible;
    protected override void OnOriginChanged() => _sr.PivotOverride = new Vector2(OriginX, 1f - OriginY);
}

/// <summary>Scrolling repeated texture (parallax backgrounds). Move it with <see cref="TilePositionX"/>/<see cref="TilePositionY"/>.</summary>
public sealed class TileSprite : GameObject<TileSprite>
{
    readonly SpriteRenderer _sr;
    readonly TextureEntry _tex;
    readonly float _w, _h;
    float _tx, _ty, _tsx = 1f, _tsy = 1f;

    public TileSprite(GameScene scene, float x, float y, float width, float height, string texture) : base(scene, "TileSprite:" + texture, x, y)
    {
        _w = width; _h = height; _tex = scene.Textures.Get(texture);
        _tex.Texture.Wrap = WrapMode.Repeat;
        _tex.Texture.MarkChanged();
        _sr = Entity.AddComponent<SpriteRenderer>();
        _sr.SizeOverride = new Vector2(width, height);
        Rebuild();
        OnOriginChanged();
    }

    public float TilePositionX { get => _tx; set { _tx = value; Rebuild(); } }
    public float TilePositionY { get => _ty; set { _ty = value; Rebuild(); } }
    public float TileScaleX { get => _tsx; set { _tsx = value; Rebuild(); } }
    public float TileScaleY { get => _tsy; set { _tsy = value; Rebuild(); } }

    void Rebuild()
    {
        float tw = _tex.Texture.Width * _tsx, th = _tex.Texture.Height * _tsy;
        var uv = new Vector4(_tx / tw, _ty / th, _w / tw, _h / th);
        _sr.Sprite = new Frame(_tex.Texture, uv, new Vector2(_w, _h), new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f };
        OnOriginChanged();
    }

    public TileSprite SetTilePosition(float x, float y) { _tx = x; _ty = y; Rebuild(); return this; }
    public override float Width => _w;
    public override float Height => _h;
    protected override void OnDepthChanged() => _sr.OrderInLayer = OrderValue;
    protected override void OnColorChanged() => _sr.Tint = FinalColor;
    protected override void OnVisibleChanged(bool visible) => _sr.Enabled = visible;
    protected override void OnOriginChanged() { if (_sr != null) _sr.PivotOverride = new Vector2(OriginX, 1f - OriginY); }
}

public sealed class TextStyle
{
    /// <summary>Font size in pixels (the built-in pixel font scales in whole steps of 8 px looks best: 8, 16, 24, 32…).</summary>
    public float FontSize { get; set; } = 16f;
    /// <summary>CSS-like color, e.g. <c>"#ffffff"</c> or <c>"#fff"</c>.</summary>
    public string Color { get; set; } = "#ffffff";
}

/// <summary>Text drawn with the built-in bitmap font (or any <see cref="BitmapFont"/>). Origin defaults to top-left like Phaser.</summary>
public sealed class Text : GameObject<Text>
{
    readonly TextRenderer _tr;
    string _text;
    float _fontSize;

    public Text(GameScene scene, float x, float y, string text, TextStyle? style = null) : base(scene, "Text", x, y)
    {
        style ??= new TextStyle();
        _text = text; _fontSize = style.FontSize;
        _tr = Entity.AddComponent<TextRenderer>();
        _tr.SortingLayer = 0;
        _tr.Text = text;
        TintColor = Colors.Parse(style.Color);
        OriginX = 0; OriginY = 0;     // Phaser text origin is top-left
        Refresh();
    }

    public string Value { get => _text; set { _text = value; Refresh(); } }
    public Text SetText(string text) { Value = text; return this; }
    public Text SetColor(string css) { TintColor = Colors.Parse(css); return this; }
    public Text SetColor(Color color) { TintColor = color; return this; }
    public Text SetFontSize(float px) { _fontSize = px; Refresh(); return this; }
    public Text SetFont(BitmapFont font) { _tr.Font = font; Refresh(); return this; }

    public override float Width => (_tr.Font ?? BitmapFont.Default).MeasureText(_text, _fontSize / (_tr.Font ?? BitmapFont.Default).CellHeight).X;
    public override float Height => (_tr.Font ?? BitmapFont.Default).MeasureText(_text, _fontSize / (_tr.Font ?? BitmapFont.Default).CellHeight).Y;

    void Refresh()
    {
        var font = _tr.Font ?? BitmapFont.Default;
        _tr.Text = _text;
        _tr.Scale = _fontSize / font.CellHeight;
        _tr.Align = OriginX;
        _tr.Offset = new Vector2(0f, Height * OriginY);
    }

    protected override void OnDepthChanged() => _tr.OrderInLayer = OrderValue;
    protected override void OnColorChanged() => _tr.Color = FinalColor;
    protected override void OnVisibleChanged(bool visible) => _tr.Enabled = visible;
    protected override void OnOriginChanged() { if (_tr != null) Refresh(); }
}

/// <summary>Filled rectangle.</summary>
public sealed class Rectangle : GameObject<Rectangle>
{
    readonly SpriteRenderer _sr;
    float _w, _h;

    public Rectangle(GameScene scene, float x, float y, float width, float height, uint fill = 0xFFFFFF, float alpha = 1f) : base(scene, "Rectangle", x, y)
    {
        _w = width; _h = height;
        _sr = Entity.AddComponent<SpriteRenderer>();
        _sr.Sprite = scene.Shapes.White;
        _sr.SizeOverride = new Vector2(width, height);
        TintColor = Colors.FromHex(fill); Alpha = alpha;
        OnOriginChanged();
    }

    public Rectangle SetFillStyle(uint rgb, float alpha = 1f) { TintColor = Colors.FromHex(rgb); Alpha = alpha; return this; }
    public Rectangle SetSize(float width, float height) { _w = width; _h = height; _sr.SizeOverride = new Vector2(width, height); Body?.Refresh(); return this; }
    public override float Width => _w;
    public override float Height => _h;
    protected override void OnDepthChanged() => _sr.OrderInLayer = OrderValue;
    protected override void OnColorChanged() => _sr.Tint = FinalColor;
    protected override void OnVisibleChanged(bool visible) => _sr.Enabled = visible;
    protected override void OnOriginChanged() { if (_sr != null) _sr.PivotOverride = new Vector2(OriginX, 1f - OriginY); }
}

/// <summary>Filled circle.</summary>
public sealed class Circle : GameObject<Circle>
{
    readonly SpriteRenderer _sr;
    float _r;

    public Circle(GameScene scene, float x, float y, float radius, uint fill = 0xFFFFFF, float alpha = 1f) : base(scene, "Circle", x, y)
    {
        _r = radius;
        _sr = Entity.AddComponent<SpriteRenderer>();
        _sr.Sprite = scene.Shapes.Disc;
        _sr.SizeOverride = new Vector2(radius * 2f, radius * 2f);
        TintColor = Colors.FromHex(fill); Alpha = alpha;
        OnOriginChanged();
    }

    public float Radius { get => _r; set { _r = value; _sr.SizeOverride = new Vector2(value * 2f, value * 2f); Body?.Refresh(); } }
    public Circle SetFillStyle(uint rgb, float alpha = 1f) { TintColor = Colors.FromHex(rgb); Alpha = alpha; return this; }
    public Circle SetRadius(float r) { Radius = r; return this; }
    public override float Width => _r * 2f;
    public override float Height => _r * 2f;
    protected override void OnDepthChanged() => _sr.OrderInLayer = OrderValue;
    protected override void OnColorChanged() => _sr.Tint = FinalColor;
    protected override void OnVisibleChanged(bool visible) => _sr.Enabled = visible;
    protected override void OnOriginChanged() { if (_sr != null) _sr.PivotOverride = new Vector2(OriginX, 1f - OriginY); }
}

/// <summary>Cached white pixel and disc frames used by <see cref="Rectangle"/> / <see cref="Circle"/>.</summary>
public sealed class ShapeAssets
{
    public Frame White { get; }
    public Frame Disc { get; }

    internal ShapeAssets()
    {
        White = new Frame(Texture2D.FromColor(Color.White, 2), pivot: new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f };
        const int n = 64;
        var t = new Texture2D(n, n) { Name = "Disc" };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - n / 2f, dy = y + 0.5f - n / 2f;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = MathUtil.Saturate((n / 2f - d) + 0.5f);
                if (a > 0f) t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        Disc = new Frame(t, pivot: new Vector2(0.5f, 0.5f)) { PixelsPerUnit = 1f };
    }
}

public sealed class ParticleConfig
{
    /// <summary>Speed range in px/s.</summary>
    public Vector2 Speed { get; set; } = new(50f, 150f);
    /// <summary>Emission angle range in degrees, Phaser convention (0 = right, 90 = down).</summary>
    public Vector2 Angle { get; set; } = new(0f, 360f);
    public float ScaleStart { get; set; } = 1f;
    public float ScaleEnd { get; set; } = 0f;
    public float AlphaStart { get; set; } = 1f;
    public float AlphaEnd { get; set; } = 0f;
    /// <summary>Particle life in milliseconds.</summary>
    public float Lifespan { get; set; } = 1000f;
    /// <summary>Downward acceleration in px/s².</summary>
    public float GravityY { get; set; }
    /// <summary>Milliseconds between emissions; -1 = only when you call <see cref="ParticleEmitter.Explode"/>.</summary>
    public float Frequency { get; set; } = -1f;
    public int Quantity { get; set; } = 1;
    public uint Tint { get; set; } = 0xFFFFFF;
}

/// <summary>Phaser-style particle emitter (wraps the engine <see cref="ParticleSystem"/>).</summary>
public sealed class ParticleEmitter : GameObject<ParticleEmitter>
{
    readonly ParticleSystem _ps;
    readonly ParticleConfig _cfg;
    GameObject? _follow;

    public ParticleEmitter(GameScene scene, float x, float y, string texture, ParticleConfig cfg) : base(scene, "Emitter", x, y)
    {
        _cfg = cfg;
        _ps = Entity.AddComponent<ParticleSystem>();
        var frame = scene.Textures.GetFrame(texture, 0);
        _ps.Sprite = frame;
        float size = frame.PixelSize.X;
        _ps.Shape = EmitterShape.Fan;
        _ps.AngleMinDegrees = -cfg.Angle.Y; _ps.AngleMaxDegrees = -cfg.Angle.X;   // Phaser clockwise-down -> math angles
        _ps.Speed = cfg.Speed;
        _ps.Lifetime = new Vector2(cfg.Lifespan / 1000f, cfg.Lifespan / 1000f);
        _ps.StartSize = new Vector2(size * cfg.ScaleStart, size * cfg.ScaleStart);
        _ps.EndSizeScale = cfg.ScaleStart > 0f ? cfg.ScaleEnd / cfg.ScaleStart : 0f;
        var c = Colors.FromHex(cfg.Tint);
        _ps.StartColor = c.WithAlpha(cfg.AlphaStart); _ps.EndColor = c.WithAlpha(cfg.AlphaEnd);
        _ps.Gravity = new Vector3(0f, -cfg.GravityY, 0f);
        _ps.SortingLayer = 5;
        _ps.Playing = cfg.Frequency > 0f;
        _ps.EmissionRate = cfg.Frequency > 0f ? cfg.Quantity * 1000f / cfg.Frequency : 0f;
        _ps.Loop = true;
    }

    public ParticleEmitter Explode(int count, float? x = null, float? y = null)
    {
        if (x.HasValue) X = x.Value;
        if (y.HasValue) Y = y.Value;
        _ps.Burst(count);
        return this;
    }

    public ParticleEmitter Start() { _ps.Playing = true; return this; }
    public ParticleEmitter Stop() { _ps.Playing = false; return this; }
    public ParticleEmitter StartFollow(GameObject target) { _follow = target; Entity.AddComponent<FollowTarget>().Target = target; return this; }
    public override float Width => 0f;
    public override float Height => 0f;
}

public sealed class FollowTarget : Component
{
    public GameObject? Target;
    protected internal override void LateUpdate(float dt)
    {
        if (Target == null || Target.Entity.IsDestroyed) return;
        var p = Target.Entity.Transform.WorldPosition;
        var me = Transform.WorldPosition;
        Transform.WorldPosition = new Vector3(p.X, p.Y, me.Z);
    }
}

/// <summary>A collection of game objects (Phaser's Group / StaticGroup / physics Group).</summary>
public sealed class Group
{
    readonly List<GameObject> _children = new();
    readonly HashSet<GameObject> _set = new();
    readonly GameScene _scene;

    public bool IsPhysics { get; }
    public bool IsStatic { get; }
    public string? DefaultKey { get; set; }
    /// <summary>-1 = unlimited. Used by <see cref="Get"/> (object pooling).</summary>
    public int MaxSize { get; set; } = -1;
    /// <summary>Applied to every body this group creates.</summary>
    public Action<Sprite>? Setup { get; set; }
    public IReadOnlyList<GameObject> Children => _children;
    public int Length => _children.Count;
    public int GetLength() => _children.Count;

    internal Group(GameScene scene, bool physics, bool isStatic) { _scene = scene; IsPhysics = physics; IsStatic = isStatic; }

    public bool Contains(GameObject go) => _set.Contains(go);

    public Group Add(GameObject go)
    {
        if (_set.Add(go)) { _children.Add(go); go.Groups.Add(this); }
        return this;
    }

    public Group Remove(GameObject go, bool destroy = false)
    {
        if (_set.Remove(go)) { _children.Remove(go); go.Groups.Remove(this); }
        if (destroy) go.Destroy();
        return this;
    }

    public Group Clear(bool destroy = false)
    {
        foreach (var c in _children.ToArray()) Remove(c, destroy);
        return this;
    }

    /// <summary>Create a new sprite inside the group (with a physics body if this is a physics group).</summary>
    public Sprite Create(float x, float y, string? key = null, int frame = 0)
    {
        key ??= DefaultKey ?? throw new InvalidOperationException("Group.Create needs a texture key (or set DefaultKey).");
        var s = new Sprite(_scene, x, y, key, frame);
        Add(s);
        if (IsPhysics) _scene.Physics.Add.Existing(s, IsStatic);
        Setup?.Invoke(s);
        return s;
    }

    /// <summary>Creates <paramref name="quantity"/> sprites in a row/column: <c>CreateMultiple("star", 12, 12, 0, 70, 0)</c>.</summary>
    public Group CreateMultiple(string key, int quantity, float x, float y, float stepX = 0f, float stepY = 0f, int frame = 0)
    {
        for (int i = 0; i < quantity; i++) Create(x + stepX * i, y + stepY * i, key, frame);
        return this;
    }

    /// <summary>Pooling: reuse an inactive sprite, or create one if the group is not full. Returns null when full.</summary>
    public Sprite? Get(float x, float y, string? key = null, int frame = 0)
    {
        foreach (var c in _children)
            if (c is Sprite s && !s.Active)
            {
                s.SetPosition(x, y); s.Active = true; s.Visible = true;
                if (key != null) s.SetTexture(key, frame);
                if (s.Body != null) s.EnableBody(true, x, y);
                return s;
            }
        if (MaxSize >= 0 && _children.Count >= MaxSize) return null;
        return Create(x, y, key, frame);
    }

    public int CountActive(bool active = true)
    {
        int n = 0; foreach (var c in _children) if (c.Active == active) n++;
        return n;
    }

    /// <summary>Phaser's <c>children.iterate</c>.</summary>
    /// <summary>Call <paramref name="action"/> for every sprite in the group (safe to add/remove while iterating).</summary>
    public Group Iterate(Action<Sprite> action) { foreach (var c in _children.ToArray()) if (c is Sprite s) action(s); return this; }
    public Group IterateObjects(Action<GameObject> action) { foreach (var c in _children.ToArray()) action(c); return this; }

    public Group RefreshBodies() { foreach (var c in _children) c.Body?.Refresh(); return this; }
    public Group SetVelocity(float x, float y) { foreach (var c in _children) c.Body?.SetVelocity(x, y); return this; }
    public Group SetAlpha(float a) { foreach (var c in _children) c.Alpha = a; return this; }
    public Group SetVisible(bool v) { foreach (var c in _children) c.Visible = v; return this; }
}

/// <summary>Phaser's <c>this.add</c>: creates game objects in the scene.</summary>
public sealed class GameObjectFactory
{
    readonly GameScene _scene;
    internal GameObjectFactory(GameScene scene) { _scene = scene; }

    public Sprite Image(float x, float y, string texture, int frame = 0) => new(_scene, x, y, texture, frame);
    public Sprite Sprite(float x, float y, string texture, int frame = 0) => new(_scene, x, y, texture, frame);
    public Text Text(float x, float y, string text, TextStyle? style = null) => new(_scene, x, y, text, style);
    public Rectangle Rectangle(float x, float y, float width, float height, uint fill = 0xFFFFFF, float alpha = 1f) => new(_scene, x, y, width, height, fill, alpha);
    public Circle Circle(float x, float y, float radius, uint fill = 0xFFFFFF, float alpha = 1f) => new(_scene, x, y, radius, fill, alpha);
    public TileSprite TileSprite(float x, float y, float width, float height, string texture) => new(_scene, x, y, width, height, texture);
    public Group Group() => new(_scene, false, false);
    public ParticleEmitter Particles(float x, float y, string texture, ParticleConfig? config = null) => new(_scene, x, y, texture, config ?? new ParticleConfig());
}
