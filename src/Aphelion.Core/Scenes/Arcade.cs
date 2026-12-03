using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Physics;
using Aphelion.Physics2D;

namespace Aphelion.Scenes;

public struct BodyFlags
{
    public bool None, Up, Down, Left, Right;
    internal void Clear() { Up = Down = Left = Right = false; None = true; }
}

/// <summary>
/// Phaser-style arcade body: an axis-aligned box or circle with velocity, bounce, drag, world-bounds collision and
/// <c>Blocked</c>/<c>Touching</c> flags. Positive Y is DOWN everywhere in this API.
/// </summary>
public sealed class ArcadeBody
{
    readonly ArcadePhysics _world;
    internal Collider2D Collider;
    internal readonly Rigidbody2D? Rb;
    readonly PhysicsMaterial _material = new() { Friction = 0f, Restitution = 0f };
    readonly bool _static;
    float _gx, _gy, _mass = 1f;
    Vector2 _bounce, _drag, _maxV = new(10000f, 10000f), _accel;
    float _bw, _bh, _ox, _oy, _radius;
    bool _customSize, _customOffset, _circle, _immovable, _allowGravity = true, _enable = true;

    public GameObject Owner { get; }
    public bool IsStatic => _static;
    public BodyFlags Blocked, Touching;
    public bool CollideWorldBounds { get; set; }

    internal ArcadeBody(ArcadePhysics world, GameObject owner, bool isStatic, bool circular = false)
    {
        _world = world; Owner = owner; _static = isStatic; _circle = circular;
        Collider = MakeCollider(circular);
        if (!isStatic)
        {
            Rb = owner.Entity.AddComponent<Rigidbody2D>();
            Rb.FreezeRotation = true;
            Rb.Drag = 0f;
        }
        owner.Entity.AddComponent<ArcadeBodyBehaviour>().Body = this;
        Blocked.Clear(); Touching.Clear();
        Refresh();
    }

    Collider2D MakeCollider(bool circle)
    {
        Collider2D c = circle ? Owner.Entity.AddComponent<CircleCollider2D>() : Owner.Entity.AddComponent<BoxCollider2D>();
        c.UseTransformScale = false;
        c.Material = _material;
        return c;
    }

    void EnsureShape()
    {
        if ((Collider is CircleCollider2D) == _circle) return;
        var old = Collider;
        Owner.Entity.RemoveComponent(old);
        Collider = MakeCollider(_circle);
        Collider.Enabled = _enable;
        _world.Rebind(this, old);
    }

    // ------------------------------------------------------------ properties (Y down)
    public float VelocityX
    {
        get => Rb?.Velocity.X ?? 0f;
        set { if (Rb != null) Rb.Velocity = new Vector2(value, Rb.Velocity.Y); }
    }
    public float VelocityY
    {
        get => Rb != null ? -Rb.Velocity.Y : 0f;
        set { if (Rb != null) Rb.Velocity = new Vector2(Rb.Velocity.X, -value); }
    }
    public Vector2 Velocity { get => new(VelocityX, VelocityY); set { VelocityX = value.X; VelocityY = value.Y; } }
    public void SetVelocity(float x, float y) { VelocityX = x; VelocityY = y; }

    public float BounceX { get => _bounce.X; set { _bounce.X = value; ApplyMaterial(); } }
    public float BounceY { get => _bounce.Y; set { _bounce.Y = value; ApplyMaterial(); } }
    public void SetBounce(float x, float y) { _bounce = new Vector2(x, y); ApplyMaterial(); }
    void ApplyMaterial() => _material.Restitution = MathF.Max(_bounce.X, _bounce.Y);

    public float GravityX { get => _gx; set { _gx = value; ApplyGravity(); } }
    public float GravityY { get => _gy; set { _gy = value; ApplyGravity(); } }
    public void SetGravity(float x, float y) { _gx = x; _gy = y; ApplyGravity(); }
    public bool AllowGravity { get => _allowGravity; set { _allowGravity = value; ApplyGravity(); } }
    void ApplyGravity()
    {
        if (Rb == null) return;
        Rb.GravityScale = _allowGravity ? 1f : 0f;
        Rb.ExtraGravity = _allowGravity ? new Vector2(_gx, -_gy) : Vector2.Zero;
    }

    public float DragX { get => _drag.X; set => _drag.X = value; }
    public float DragY { get => _drag.Y; set => _drag.Y = value; }
    public void SetDrag(float x, float y) { _drag = new Vector2(x, y); }
    public void SetMaxVelocity(float x, float y) { _maxV = new Vector2(x, y); }
    public float AccelerationX { get => _accel.X; set => _accel.X = value; }
    public float AccelerationY { get => _accel.Y; set => _accel.Y = value; }
    public void SetAcceleration(float x, float y) { _accel = new Vector2(x, y); }

    public float Mass { get => _mass; set { _mass = value; if (Rb != null) Rb.Mass = _immovable ? 1e6f : value; } }
    /// <summary>Immovable bodies are not pushed by collisions but can still move under their own velocity (moving platforms).</summary>
    public bool Immovable { get => _immovable; set { _immovable = value; if (Rb != null) Rb.Mass = value ? 1e6f : _mass; } }

    public bool Enable
    {
        get => _enable;
        set { _enable = value; Collider.Enabled = value; if (Rb != null) Rb.Enabled = value; }
    }

    public bool OnFloor() => Blocked.Down || Touching.Down;
    public bool OnCeiling() => Blocked.Up || Touching.Up;
    public bool OnWall() => Blocked.Left || Blocked.Right || Touching.Left || Touching.Right;

    // ------------------------------------------------------------ shape
    public void SetSize(float width, float height, bool center = true)
    {
        _bw = width; _bh = height; _customSize = true; _circle = false;
        if (center) _customOffset = false;
        EnsureShape();
        Refresh();
    }
    public void SetCircle(float radius, float? offsetX = null, float? offsetY = null)
    {
        _radius = radius; _circle = true; _customSize = true;
        _customOffset = offsetX.HasValue || offsetY.HasValue;
        if (_customOffset) { _ox = offsetX ?? 0f; _oy = offsetY ?? 0f; }
        EnsureShape();
        Refresh();
    }
    public void SetOffset(float x, float y) { _ox = x; _oy = y; _customOffset = true; Refresh(); }

    public float Width { get; private set; }
    public float Height { get; private set; }
    /// <summary>Top-left of the body in game pixels (Y down).</summary>
    public Vector2 Position
    {
        get { var b = Collider.WorldBounds; return new Vector2(b.Min.X, -b.Max.Y); }
    }
    public Vector2 Center { get { var b = Collider.WorldBounds; return new Vector2((b.Min.X + b.Max.X) * 0.5f, -(b.Min.Y + b.Max.Y) * 0.5f); } }

    /// <summary>Re-fits the body to the owner's size/scale/origin.</summary>
    public void Refresh()
    {
        float sx = MathF.Abs(Owner.ScaleX), sy = MathF.Abs(Owner.ScaleY);
        float dw = Owner.DisplayWidth, dh = Owner.DisplayHeight;
        float w, h, offX, offY;
        if (_circle)
        {
            float r = _radius * MathF.Max(sx, sy);
            w = h = r * 2f;
            offX = _customOffset ? _ox * sx : dw * 0.5f - r;
            offY = _customOffset ? _oy * sy : dh * 0.5f - r;
        }
        else
        {
            w = _customSize ? _bw * sx : dw;
            h = _customSize ? _bh * sy : dh;
            offX = _customOffset ? _ox * sx : (dw - w) * 0.5f;
            offY = _customOffset ? _oy * sy : (dh - h) * 0.5f;
        }
        Width = w; Height = h;
        // body center relative to the owner's position, Y down, then flipped to engine Y up
        float cx = -Owner.OriginX * dw + offX + w * 0.5f;
        float cy = -Owner.OriginY * dh + offY + h * 0.5f;
        if (Collider is CircleCollider2D circle) circle.Radius = Math.Max(w * 0.5f, 0.01f);
        else if (Collider is BoxCollider2D box) box.Size = new Vector2(Math.Max(w, 0.01f), Math.Max(h, 0.01f));
        Collider.Offset = new Vector2(cx, -cy);
    }

    /// <summary>Teleport the owner and stop moving.</summary>
    public void Reset(float x, float y)
    {
        Owner.X = x; Owner.Y = y;
        if (Rb != null) { Rb.Velocity = Vector2.Zero; }
        Blocked.Clear(); Touching.Clear();
    }

    public void Stop() { if (Rb != null) Rb.Velocity = Vector2.Zero; }

    // ------------------------------------------------------------ per-step behaviour
    internal void PreStep(float dt)
    {
        Touching.Clear();
        if (Rb == null || !_enable) return;
        var v = Velocity;
        if (_accel.X != 0f) v.X += _accel.X * dt;
        else if (_drag.X > 0f) v.X = MoveToward(v.X, 0f, _drag.X * dt);
        if (_accel.Y != 0f) v.Y += _accel.Y * dt;
        else if (_drag.Y > 0f) v.Y = MoveToward(v.Y, 0f, _drag.Y * dt);
        v.X = MathUtil.Clamp(v.X, -_maxV.X, _maxV.X);
        v.Y = MathUtil.Clamp(v.Y, -_maxV.Y, _maxV.Y);
        Velocity = v;
    }

    static float MoveToward(float v, float target, float maxDelta) =>
        MathF.Abs(target - v) <= maxDelta ? target : v + MathF.Sign(target - v) * maxDelta;

    internal void PostFrame()
    {
        Blocked.Clear();
        if (!CollideWorldBounds || !_enable || Rb == null) return;
        var wb = _world.World;
        var b = Collider.WorldBounds;
        float left = b.Min.X, right = b.Max.X, top = -b.Max.Y, bottom = -b.Min.Y;
        float vx = VelocityX, vy = VelocityY;
        if (wb.CheckLeft && left < wb.X) { Owner.X += wb.X - left; if (vx < 0f) VelocityX = -vx * _bounce.X; Blocked.Left = true; }
        else if (wb.CheckRight && right > wb.X + wb.Width) { Owner.X -= right - (wb.X + wb.Width); if (vx > 0f) VelocityX = -vx * _bounce.X; Blocked.Right = true; }
        if (wb.CheckUp && top < wb.Y) { Owner.Y += wb.Y - top; if (vy < 0f) VelocityY = -vy * _bounce.Y; Blocked.Up = true; }
        else if (wb.CheckDown && bottom > wb.Y + wb.Height) { Owner.Y -= bottom - (wb.Y + wb.Height); if (vy > 0f) VelocityY = -vy * _bounce.Y; Blocked.Down = true; }
        if (Blocked.Up || Blocked.Down || Blocked.Left || Blocked.Right) Blocked.None = false;
    }

    internal void NoteContact(Vector2 normalFromThisToOther)
    {
        // engine normal is Y up: other below us => normal.Y < 0
        if (normalFromThisToOther.Y < -0.5f) Touching.Down = true;
        else if (normalFromThisToOther.Y > 0.5f) Touching.Up = true;
        if (normalFromThisToOther.X > 0.5f) Touching.Right = true;
        else if (normalFromThisToOther.X < -0.5f) Touching.Left = true;
        Touching.None = false;
    }
}

/// <summary>Runs an <see cref="ArcadeBody"/>'s per-step logic (drag/acceleration before physics, world bounds after).</summary>
public sealed class ArcadeBodyBehaviour : Component
{
    public ArcadeBody? Body;
    protected internal override void FixedUpdate(float dt) => Body?.PreStep(dt);
    protected internal override void LateUpdate(float dt) => Body?.PostFrame();
}

public sealed class ArcadeWorld
{
    readonly GameScene _scene;
    internal ArcadeWorld(GameScene scene, float w, float h) { _scene = scene; X = 0; Y = 0; Width = w; Height = h; }

    public float X { get; private set; }
    public float Y { get; private set; }
    public float Width { get; private set; }
    public float Height { get; private set; }
    public bool CheckLeft { get; set; } = true;
    public bool CheckRight { get; set; } = true;
    public bool CheckUp { get; set; } = true;
    public bool CheckDown { get; set; } = true;

    /// <summary>World bounds that bodies with <c>CollideWorldBounds</c> stay inside (Y down, top-left origin).</summary>
    public void SetBounds(float x, float y, float width, float height, bool left = true, bool right = true, bool up = true, bool down = true)
    {
        X = x; Y = y; Width = width; Height = height;
        CheckLeft = left; CheckRight = right; CheckUp = up; CheckDown = down;
    }

    /// <summary>World gravity in px/s², +Y down.</summary>
    public Vector2 Gravity
    {
        get { var g = _scene.World.GetSystem<PhysicsWorld2D>()!.Gravity; return new Vector2(g.X, -g.Y); }
        set { _scene.World.GetSystem<PhysicsWorld2D>()!.Gravity = new Vector2(value.X, -value.Y); }
    }
}

public sealed class ArcadeCollider
{
    internal readonly object A, B;
    internal readonly bool IsOverlap;
    internal readonly Action<GameObject, GameObject>? Callback;
    internal bool Removed;
    internal ArcadeCollider(object a, object b, bool overlap, Action<GameObject, GameObject>? cb) { A = a; B = b; IsOverlap = overlap; Callback = cb; }
    /// <summary>Stop checking this pair.</summary>
    public void Destroy() => Removed = true;
}

/// <summary>Phaser's <c>this.physics</c>.</summary>
public sealed class ArcadePhysics
{
    readonly GameScene _scene;
    readonly List<ArcadeCollider> _defs = new();
    readonly Dictionary<Collider2D, GameObject> _owners = new();
    readonly PhysicsWorld2D _engine;

    public ArcadeFactory Add { get; }
    public ArcadeWorld World { get; }

    internal ArcadePhysics(GameScene scene, ArcadeOptions options, int gameWidth, int gameHeight)
    {
        _scene = scene;
        _engine = scene.World.GetSystem<PhysicsWorld2D>()!;
        World = new ArcadeWorld(scene, gameWidth, gameHeight) { Gravity = options.Gravity };
        Add = new ArcadeFactory(scene, this);
        _engine.PairRule = Rule;
    }

    public void Pause() => _engine.Paused = true;
    public void Resume() => _engine.Paused = false;
    public bool IsPaused => _engine.Paused;

    public ArcadeCollider Collide(object a, object b, Action<GameObject, GameObject>? callback = null) => Add.Collider(a, b, callback);
    public ArcadeCollider Overlap(object a, object b, Action<GameObject, GameObject>? callback = null) => Add.Overlap(a, b, callback);

    internal void Register(ArcadeBody body) => Register(body.Collider, body.Owner, body);

    /// <summary>Register a static collider that belongs to a game object without an arcade body (tilemap layers).</summary>
    internal void RegisterStatic(GameObject owner, Collider2D collider) => Register(collider, owner, null);

    void Register(Collider2D col, GameObject owner, ArcadeBody? body)
    {
        _owners[col] = owner;
        col.CollisionEnter += c => OnCollision(col, body, c);
        col.CollisionStay += c => OnCollision(col, body, c);
        col.TriggerEnter += other => OnOverlap(col, other);
        col.TriggerStay += other => OnOverlap(col, other);
    }

    /// <summary>Outlines every body/collider (blue = static, green = dynamic) into <paramref name="g"/>. Enabled by <c>ArcadeOptions.Debug</c>.</summary>
    internal void DrawDebug(Graphics g)
    {
        foreach (var kv in _owners)
        {
            var col = kv.Key;
            if (!col.IsActive) continue;
            var b = col.WorldBounds;
            if (float.IsInfinity(b.Min.X) || float.IsInfinity(b.Max.X)) continue;
            bool isStatic = kv.Value.Body?.IsStatic ?? true;
            g.LineStyle(1f, isStatic ? 0x4aa3ffu : 0x22ee66u);
            g.StrokeRect(b.Min.X, -b.Max.Y, b.Max.X - b.Min.X, b.Max.Y - b.Min.Y);
        }
    }

    internal void Rebind(ArcadeBody body, Collider2D old)
    {
        _owners.Remove(old);
        Register(body);
    }

    internal void Forget(GameObject go)
    {
        if (go.Body != null) _owners.Remove(go.Body.Collider);
    }

    internal void AddDef(ArcadeCollider def) => _defs.Add(def);

    static bool Matches(object o, GameObject go) => o switch
    {
        Group g => g.Contains(go),
        GameObject x => x == go,
        IEnumerable<GameObject> list => Contains(list, go),
        _ => false
    };
    static bool Contains(IEnumerable<GameObject> list, GameObject go) { foreach (var x in list) if (x == go) return true; return false; }

    PairMode Rule(Collider2D ca, Collider2D cb)
    {
        if (!_owners.TryGetValue(ca, out var a) || !_owners.TryGetValue(cb, out var b)) return PairMode.Default;
        var result = PairMode.Ignore;
        for (int i = _defs.Count - 1; i >= 0; i--)
        {
            var d = _defs[i];
            if (d.Removed) { _defs.RemoveAt(i); continue; }
            if ((Matches(d.A, a) && Matches(d.B, b)) || (Matches(d.A, b) && Matches(d.B, a)))
            {
                if (!d.IsOverlap) return PairMode.Default;
                result = PairMode.Overlap;
            }
        }
        return result;
    }

    void OnCollision(Collider2D self, ArcadeBody? body, Collision2D c)
    {
        body?.NoteContact(c.Normal);
        if (!_owners.TryGetValue(c.Other, out var other) || !_owners.TryGetValue(self, out var me)) return;
        if (self.ColliderId > c.Other.ColliderId) return;   // both colliders raise the event: handle each pair once
        Dispatch(me, other, false);
    }

    void OnOverlap(Collider2D self, Collider2D otherCollider)
    {
        if (!_owners.TryGetValue(otherCollider, out var other) || !_owners.TryGetValue(self, out var me)) return;
        if (self.ColliderId > otherCollider.ColliderId) return;
        Dispatch(me, other, true);
    }

    void Dispatch(GameObject a, GameObject b, bool overlap)
    {
        foreach (var d in _defs.ToArray())
        {
            if (d.Removed || d.IsOverlap != overlap || d.Callback == null) continue;
            if (Matches(d.A, a) && Matches(d.B, b)) d.Callback(a, b);
            else if (Matches(d.A, b) && Matches(d.B, a)) d.Callback(b, a);
        }
    }
}

/// <summary>Phaser's <c>this.physics.add</c>.</summary>
public sealed class ArcadeFactory
{
    readonly GameScene _scene;
    readonly ArcadePhysics _physics;
    internal ArcadeFactory(GameScene scene, ArcadePhysics physics) { _scene = scene; _physics = physics; }

    /// <summary>Sprite with a dynamic body (gravity, velocity, collisions).</summary>
    public Sprite Sprite(float x, float y, string texture, int frame = 0) => Existing(new Sprite(_scene, x, y, texture, frame), false);
    public Sprite Image(float x, float y, string texture, int frame = 0) => Sprite(x, y, texture, frame);
    /// <summary>Sprite with a static (immovable, never moving) body.</summary>
    public Sprite StaticSprite(float x, float y, string texture, int frame = 0) => Existing(new Sprite(_scene, x, y, texture, frame), true);
    public Sprite StaticImage(float x, float y, string texture, int frame = 0) => StaticSprite(x, y, texture, frame);

    public Group Group() => new(_scene, true, false);
    public Group StaticGroup() => new(_scene, true, true);

    /// <summary>Give any game object an arcade body (Phaser's <c>physics.add.existing</c>). Circles get a circular body automatically.</summary>
    public T Existing<T>(T go, bool isStatic = false) where T : GameObject
    {
        if (go.Body != null) return go;
        var body = CreateBody(go, isStatic);
        go.Body = body;
        _physics.Register(body);
        return go;
    }

    ArcadeBody CreateBody(GameObject go, bool isStatic)
    {
        // Circle shapes use a circle collider; everything else a box.
        if (go is Circle circle)
        {
            var body = new ArcadeBody(_physics, go, isStatic, circular: true);
            body.SetCircle(circle.Radius);
            return body;
        }
        return new ArcadeBody(_physics, go, isStatic, circular: false);
    }

    /// <summary>Make two objects/groups collide (and optionally call you back on contact). Without a collider pair, bodies pass through each other.</summary>
    public ArcadeCollider Collider(object a, object b, Action<GameObject, GameObject>? callback = null)
    {
        var c = new ArcadeCollider(a, b, false, callback); _physics.AddDef(c); return c;
    }

    public ArcadeCollider Collider<TA, TB>(object a, object b, Action<TA, TB> callback) where TA : GameObject where TB : GameObject =>
        Collider(a, b, (x, y) => callback((TA)x, (TB)y));

    /// <summary>Report overlaps without any physical response (pickups, triggers).</summary>
    public ArcadeCollider Overlap(object a, object b, Action<GameObject, GameObject>? callback = null)
    {
        var c = new ArcadeCollider(a, b, true, callback); _physics.AddDef(c); return c;
    }

    public ArcadeCollider Overlap<TA, TB>(object a, object b, Action<TA, TB> callback) where TA : GameObject where TB : GameObject =>
        Overlap(a, b, (x, y) => callback((TA)x, (TB)y));
}
