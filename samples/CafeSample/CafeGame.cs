using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion;
using Aphelion.Effects;
using Aphelion.Iso2D;
using Aphelion.Mathematics;
using Aphelion.Rendering;
using Aphelion.Window;

namespace CafeSample;

/// <summary>
/// Isometric cafe demo. Run `aphelion dev samples/CafeSample`, then edit this file and save:
/// change a color, the layout or the customer speed and the window updates without restarting.
/// Controls: left click = walk there, right click = place / remove a table, F5 = force rebuild.
/// </summary>
public sealed class CafeGame : IGameModule
{
    const int W = 14, H = 12;

    // ---- tweak these while the window is open ----
    static readonly Color FloorA = new(0.93f, 0.82f, 0.70f);
    static readonly Color FloorB = new(0.88f, 0.74f, 0.62f);
    static readonly Color WallColor = new(0.55f, 0.72f, 0.85f);
    static readonly Color TableColor = new(0.80f, 0.55f, 0.35f);
    const float CustomerSpawnSeconds = 3f;
    const float CustomerSpeed = 2.2f;
    // ----------------------------------------------

    Game _game = null!;
    IsoMap _map = null!;
    Camera _cam = null!;
    Sprite _tableSprite = null!;
    readonly Dictionary<Cell, Entity> _tables = new();

    public void Load(GameContext ctx)
    {
        _game = ctx.Game;
        var scene = ctx.Scene;
        var worldE = scene.CreateEntity("World");
        _map = worldE.AddComponent<IsoMap>();
        _map.Resize(W, H);

        // Camera framed on the middle of the room, pixel-perfect (1 unit = 32 px).
        var center = _map.Projection.GridToWorld2D(W / 2f, H / 2f);
        _cam = scene.CreateEntity("Camera", new Vector3(center.X, center.Y, 50)).AddComponent<Camera>();
        _cam.SetPixelsPerUnit(ProcArt.Ppu, ctx.Config.Height);
        _cam.ClearColor = new Color(0.45f, 0.75f, 0.35f);

        // Floor
        var floor = ProcArt.FloorTile(FloorA, FloorB);
        for (int x = 0; x < W; x++)
            for (int y = 0; y < H; y++)
                _map.Spawn("Floor", x, y, 1, 1, floor, blocking: false)!.GetComponent<SpriteRenderer>()!.SortingLayer = -1;

        // Back walls along the two far edges
        var wall = ProcArt.Block(1, 1, 70, WallColor);
        for (int x = 0; x < W; x++) _map.Spawn("Wall", x, 0, 1, 1, wall);
        for (int y = 1; y < H; y++) _map.Spawn("Wall", 0, y, 1, 1, wall);

        // Counter + espresso machine (with steam)
        _map.Spawn("Counter", 2, 2, 5, 1, ProcArt.Block(5, 1, 28, new Color(0.9f, 0.45f, 0.55f)));
        // The counter already occupies that cell, so the machine is a non-blocking decoration drawn on top of it.
        var deco = _map.Spawn("Espresso", 3, 2, 1, 1, ProcArt.Block(1, 1, 22, new Color(0.35f, 0.35f, 0.4f)), blocking: false)!;
        deco.GetComponent<SpriteRenderer>()!.OrderInLayer = 1;
        var steam = scene.CreateEntity("Steam");
        steam.Transform.SetParent(deco.Transform);
        steam.Transform.LocalPosition = new Vector3(0, 1.6f, 0.002f);
        var ps = steam.AddComponent<ParticleSystem>();
        ps.EmissionRate = 14; ps.Lifetime = new Vector2(1.2f, 2f); ps.Speed = new Vector2(0.3f, 0.6f);
        ps.StartSize = new Vector2(0.2f, 0.35f); ps.EndSizeScale = 2.2f; ps.ConeAngleDegrees = 12;
        ps.StartColor = new Color(1, 1, 1, 0.55f); ps.EndColor = new Color(1, 1, 1, 0);
        ps.Gravity = new Vector3(0, 0.25f, 0);

        // A few tables
        _tableSprite = ProcArt.Block(1, 1, 18, TableColor);
        foreach (var (x, y) in new[] { (4, 6), (8, 6), (6, 9), (10, 9), (10, 3) }) AddTable(x, y);

        // The player character
        var player = SpawnPerson("Player", new Cell(12, 10), new Color(0.9f, 0.35f, 0.4f), new Color(0.25f, 0.15f, 0.1f));
        player.AddComponent<PlayerControl>().Init(this);

        // Customers arrive over time
        var spawner = scene.CreateEntity("Spawner").AddComponent<CustomerSpawner>();
        spawner.Init(this, CustomerSpawnSeconds, CustomerSpeed);
    }

    public void Unload() { _tables.Clear(); }

    // -------------------------------------------------------------- helpers
    internal IsoMap Map => _map;
    internal Camera Cam => _cam;
    internal Vector2 ViewportSize => (_game.Renderer as GlWindowBackend)?.WindowSize ?? new Vector2(1280, 720);

    internal Entity SpawnPerson(string name, Cell cell, Color body, Color hair)
    {
        var e = _map.Spawn(name, cell.X, cell.Y, 1, 1, ProcArt.Character(body, hair), blocking: false)!;
        e.AddComponent<IsoAgent>();
        return e;
    }

    internal void ToggleTable(Cell c)
    {
        if (_tables.TryGetValue(c, out var existing))
        {
            _map.Grid.Remove(existing.GetComponent<IsoObject>()!.GridId);
            existing.Destroy(); _tables.Remove(c);
        }
        else AddTable(c.X, c.Y);
    }

    void AddTable(int x, int y)
    {
        var e = _map.Spawn("Table", x, y, 1, 1, _tableSprite);
        if (e != null) _tables[new Cell(x, y)] = e;
    }

    internal Cell? PickCell(Vector2 mousePixels, Vector2 viewportPixels)
    {
        if (viewportPixels.X <= 0) return null;
        var ray = _cam.ViewportPointToRay(new Vector2(mousePixels.X / viewportPixels.X, 1f - mousePixels.Y / viewportPixels.Y));
        var (cx, cy) = _map.Projection.WorldToCell(new Vector2(ray.Origin.X, ray.Origin.Y));
        return _map.Grid.InBounds(cx, cy) ? new Cell(cx, cy) : null;
    }
}

public sealed class PlayerControl : Component
{
    CafeGame _game = null!;
    public void Init(CafeGame g) { _game = g; }

    protected override void Update(float dt)
    {
        bool left = Input.WasMousePressed(0), right = Input.WasMousePressed(1);
        if (!left && !right) return;
        var cell = _game.PickCell(Input.MousePosition, _game.ViewportSize);
        if (cell == null) return;
        if (left) Entity.GetComponent<IsoAgent>()!.MoveTo(cell.Value.X, cell.Value.Y);
        if (right) _game.ToggleTable(cell.Value);
    }
}

public sealed class CustomerSpawner : Component
{
    CafeGame _game = null!; float _every, _speed, _t; readonly Random _rng = new(7);
    static readonly Color[] Palette = { new(0.3f, 0.6f, 0.9f), new(0.95f, 0.8f, 0.3f), new(0.5f, 0.8f, 0.5f), new(0.75f, 0.5f, 0.85f) };

    public void Init(CafeGame g, float every, float speed) { _game = g; _every = every; _speed = speed; _t = every; }

    protected override void Update(float dt)
    {
        _t += dt;
        if (_t < _every) return;
        _t = 0;
        var grid = _game.Map.Grid;
        var entry = new Cell(12, 10);
        // pick a random reachable seat near a table
        for (int tries = 0; tries < 20; tries++)
        {
            int x = _rng.Next(1, grid.Width), y = _rng.Next(1, grid.Height);
            if (!grid.IsWalkable(x, y)) continue;
            var path = AStar.FindPath(grid, entry, new Cell(x, y));
            if (path == null) continue;
            var c = _game.SpawnPerson("Customer", entry, Palette[_rng.Next(Palette.Length)], new Color(0.2f, 0.2f, 0.25f));
            var agent = c.GetComponent<IsoAgent>()!; agent.Speed = _speed;
            c.AddComponent<Customer>().Init(entry, x, y, (float)(2 + _rng.NextDouble() * 3));
            break;
        }
    }
}

public sealed class Customer : Component
{
    enum State { GoingIn, Sitting, Leaving }
    State _state; Cell _exit; float _stay, _t;
    int _tx, _ty;

    public void Init(Cell exit, int tx, int ty, float stay) { _exit = exit; _tx = tx; _ty = ty; _stay = stay; }

    protected override void OnStart()
    {
        var a = Entity.GetComponent<IsoAgent>()!;
        a.MoveTo(_tx, _ty);
        a.Arrived += () => { if (_state == State.GoingIn) { _state = State.Sitting; _t = 0; } else if (_state == State.Leaving) Entity.Destroy(); };
    }

    protected override void Update(float dt)
    {
        if (_state != State.Sitting) return;
        _t += dt;
        if (_t >= _stay) { _state = State.Leaving; Entity.GetComponent<IsoAgent>()!.MoveTo(_exit.X, _exit.Y); }
    }
}
