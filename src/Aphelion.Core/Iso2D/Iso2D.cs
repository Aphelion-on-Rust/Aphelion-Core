using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.Iso2D;

/// <summary>
/// Grid &lt;-&gt; world mapping for isometric (2:1 diamond) maps, the layout used by cafe / store / mall builder games.
/// World space: +X right, +Y up. Grid (0,0) is the top corner of the diamond; +gx runs down-right, +gy runs down-left.
/// The Z of the returned position is a depth key: larger = nearer the camera = drawn later.
/// </summary>
public readonly struct IsoProjection
{
    public readonly float TileWidth, TileHeight, ElevationUnit;

    public IsoProjection(float tileWidth = 2f, float tileHeight = 1f, float elevationUnit = 1f)
    { TileWidth = tileWidth; TileHeight = tileHeight; ElevationUnit = elevationUnit; }

    public Vector2 GridToWorld2D(float gx, float gy, float gz = 0f) =>
        new((gx - gy) * TileWidth * 0.5f, -(gx + gy) * TileHeight * 0.5f + gz * ElevationUnit);

    public static float DepthKey(float gx, float gy, float gz = 0f) => (gx + gy) * 0.01f + gz * 0.001f;

    public Vector3 GridToWorld(float gx, float gy, float gz = 0f)
    {
        var p = GridToWorld2D(gx, gy, gz);
        return new Vector3(p.X, p.Y, DepthKey(gx, gy, gz));
    }

    /// <summary>Inverse of <see cref="GridToWorld2D"/> for ground-level (gz = 0) picking.</summary>
    public Vector2 WorldToGrid(Vector2 world, float gz = 0f)
    {
        float a = world.X / (TileWidth * 0.5f);                    // gx - gy
        float b = -(world.Y - gz * ElevationUnit) / (TileHeight * 0.5f); // gx + gy
        return new Vector2((a + b) * 0.5f, (b - a) * 0.5f);
    }

    public (int x, int y) WorldToCell(Vector2 world) =>
        (ToInt(WorldToGrid(world).X), ToInt(WorldToGrid(world).Y));

    static int ToInt(float v) => (int)MathF.Floor(v + 0.5f);
}

public readonly record struct Cell(int X, int Y);

/// <summary>Walkability + occupancy grid with footprint placement.</summary>
public sealed class IsoGrid
{
    readonly bool[,] _blocked;
    readonly int[,] _occupant;
    readonly Dictionary<int, (int x, int y, int w, int h)> _objects = new();
    int _nextId = 1;

    public int Width { get; }
    public int Height { get; }

    public IsoGrid(int width, int height)
    {
        Width = width; Height = height;
        _blocked = new bool[width, height];
        _occupant = new int[width, height];
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public bool IsWalkable(int x, int y) => InBounds(x, y) && !_blocked[x, y] && _occupant[x, y] == 0;
    public void SetBlocked(int x, int y, bool blocked) { if (InBounds(x, y)) _blocked[x, y] = blocked; }
    public int OccupantAt(int x, int y) => InBounds(x, y) ? _occupant[x, y] : 0;

    public bool CanPlace(int x, int y, int w, int h, int ignoreId = 0)
    {
        for (int i = x; i < x + w; i++)
            for (int j = y; j < y + h; j++)
                if (!InBounds(i, j) || _blocked[i, j] || (_occupant[i, j] != 0 && _occupant[i, j] != ignoreId)) return false;
        return true;
    }

    /// <summary>Places a footprint and returns its id, or 0 if it does not fit.</summary>
    public int Place(int x, int y, int w = 1, int h = 1)
    {
        if (!CanPlace(x, y, w, h)) return 0;
        int id = _nextId++;
        for (int i = x; i < x + w; i++) for (int j = y; j < y + h; j++) _occupant[i, j] = id;
        _objects[id] = (x, y, w, h);
        return id;
    }

    public bool Move(int id, int nx, int ny)
    {
        if (!_objects.TryGetValue(id, out var o) || !CanPlace(nx, ny, o.w, o.h, id)) return false;
        Clear(id, o);
        for (int i = nx; i < nx + o.w; i++) for (int j = ny; j < ny + o.h; j++) _occupant[i, j] = id;
        _objects[id] = (nx, ny, o.w, o.h);
        return true;
    }

    public void Remove(int id)
    {
        if (!_objects.TryGetValue(id, out var o)) return;
        Clear(id, o); _objects.Remove(id);
    }

    void Clear(int id, (int x, int y, int w, int h) o)
    {
        for (int i = o.x; i < o.x + o.w; i++) for (int j = o.y; j < o.y + o.h; j++) if (_occupant[i, j] == id) _occupant[i, j] = 0;
    }
}

public static class AStar
{
    static readonly (int dx, int dy, float cost)[] Dirs4 = { (1, 0, 1f), (-1, 0, 1f), (0, 1, 1f), (0, -1, 1f) };
    static readonly (int dx, int dy, float cost)[] Dirs8 =
    {
        (1, 0, 1f), (-1, 0, 1f), (0, 1, 1f), (0, -1, 1f),
        (1, 1, 1.4142f), (1, -1, 1.4142f), (-1, 1, 1.4142f), (-1, -1, 1.4142f)
    };

    /// <summary>Returns the path from start to goal inclusive, or null if unreachable. Diagonals never cut corners.</summary>
    public static List<Cell>? FindPath(IsoGrid grid, Cell start, Cell goal, bool diagonals = true, bool goalMayBeBlocked = false)
    {
        if (!grid.InBounds(start.X, start.Y) || !grid.InBounds(goal.X, goal.Y)) return null;
        if (!goalMayBeBlocked && !grid.IsWalkable(goal.X, goal.Y)) return null;

        var open = new PriorityQueue<Cell, float>();
        var g = new Dictionary<Cell, float> { [start] = 0f };
        var from = new Dictionary<Cell, Cell>();
        var closed = new HashSet<Cell>();
        open.Enqueue(start, 0f);
        var dirs = diagonals ? Dirs8 : Dirs4;

        while (open.Count > 0)
        {
            var cur = open.Dequeue();
            if (cur == goal) return Reconstruct(from, cur);
            if (!closed.Add(cur)) continue;

            foreach (var (dx, dy, cost) in dirs)
            {
                var nb = new Cell(cur.X + dx, cur.Y + dy);
                bool walkable = grid.IsWalkable(nb.X, nb.Y) || (goalMayBeBlocked && nb == goal && grid.InBounds(nb.X, nb.Y));
                if (!walkable || closed.Contains(nb)) continue;
                if (dx != 0 && dy != 0 && (!grid.IsWalkable(cur.X + dx, cur.Y) || !grid.IsWalkable(cur.X, cur.Y + dy))) continue;

                float ng = g[cur] + cost;
                if (g.TryGetValue(nb, out var old) && ng >= old) continue;
                g[nb] = ng; from[nb] = cur;
                float h = diagonals ? Octile(nb, goal) : MathF.Abs(nb.X - goal.X) + MathF.Abs(nb.Y - goal.Y);
                open.Enqueue(nb, ng + h);
            }
        }
        return null;
    }

    static float Octile(Cell a, Cell b)
    {
        float dx = MathF.Abs(a.X - b.X), dy = MathF.Abs(a.Y - b.Y);
        return (dx + dy) + (1.4142f - 2f) * MathF.Min(dx, dy);
    }

    static List<Cell> Reconstruct(Dictionary<Cell, Cell> from, Cell cur)
    {
        var path = new List<Cell> { cur };
        while (from.TryGetValue(cur, out var p)) { cur = p; path.Add(cur); }
        path.Reverse();
        return path;
    }
}

/// <summary>Owns the grid + projection and spawns grid-aligned entities.</summary>
public sealed class IsoMap : Component
{
    public IsoProjection Projection { get; set; } = new IsoProjection();
    public IsoGrid Grid { get; private set; } = new IsoGrid(16, 16);

    public void Resize(int w, int h) => Grid = new IsoGrid(w, h);

    /// <summary>Creates an entity occupying a footprint. Returns null if the footprint is blocked.</summary>
    public Entity? Spawn(string name, int gx, int gy, int w = 1, int h = 1, Sprite? sprite = null, bool blocking = true)
    {
        int id = blocking ? Grid.Place(gx, gy, w, h) : 1;
        if (id == 0) return null;
        var e = Scene.CreateEntity(name);
        var io = e.AddComponent<IsoObject>();
        io.Map = this; io.GridId = blocking ? id : 0;
        io.FootprintW = w; io.FootprintH = h;
        io.GridPosition = new Vector3(gx, gy, 0);
        if (sprite != null) e.AddComponent<SpriteRenderer>().Sprite = sprite;
        io.Sync();
        return e;
    }
}

/// <summary>Positions its entity from grid coordinates; the depth key makes sprites sort correctly.</summary>
public sealed class IsoObject : Component
{
    public IsoMap? Map { get; set; }
    public int GridId { get; internal set; }
    public Vector3 GridPosition { get; set; }
    public int FootprintW { get; set; } = 1;
    public int FootprintH { get; set; } = 1;

    /// <summary>Anchor at the center of the footprint's ground rectangle, depth from its front-most cell.</summary>
    public void Sync()
    {
        if (Map == null) return;
        float cx = GridPosition.X + (FootprintW - 1) * 0.5f, cy = GridPosition.Y + (FootprintH - 1) * 0.5f;
        var p = Map.Projection.GridToWorld2D(cx, cy, GridPosition.Z);
        float depth = IsoProjection.DepthKey(GridPosition.X + FootprintW - 1, GridPosition.Y + FootprintH - 1, GridPosition.Z);
        Transform.WorldPosition = new Vector3(p.X, p.Y, depth);
    }

    protected internal override void LateUpdate(float dt) => Sync();
}

/// <summary>Walks along an A* path across the grid at <see cref="Speed"/> cells per second.</summary>
public sealed class IsoAgent : Component
{
    List<Cell>? _path; int _next;
    public float Speed { get; set; } = 2.5f;
    public bool IsMoving => _path != null;
    public Cell CurrentCell { get; private set; }
    public event Action? Arrived;

    public bool MoveTo(int x, int y)
    {
        var io = Entity.GetComponent<IsoObject>();
        if (io?.Map == null) return false;
        var start = new Cell((int)MathF.Round(io.GridPosition.X), (int)MathF.Round(io.GridPosition.Y));
        var path = AStar.FindPath(io.Map.Grid, start, new Cell(x, y), diagonals: true, goalMayBeBlocked: false);
        if (path == null) return false;
        _path = path; _next = 1;
        if (path.Count <= 1) { _path = null; Arrived?.Invoke(); }
        return true;
    }

    protected internal override void Update(float dt)
    {
        var io = Entity.GetComponent<IsoObject>();
        if (io == null) return;
        CurrentCell = new Cell((int)MathF.Round(io.GridPosition.X), (int)MathF.Round(io.GridPosition.Y));
        if (_path == null) return;

        float remaining = Speed * dt;
        while (remaining > 0f && _path != null)
        {
            var target = new Vector2(_path[_next].X, _path[_next].Y);
            var pos = new Vector2(io.GridPosition.X, io.GridPosition.Y);
            var delta = target - pos; float dist = delta.Length();
            if (dist <= remaining)
            {
                io.GridPosition = new Vector3(target.X, target.Y, io.GridPosition.Z);
                remaining -= dist; _next++;
                if (_next >= _path.Count) { _path = null; Arrived?.Invoke(); }
            }
            else
            {
                var np = pos + delta / dist * remaining;
                io.GridPosition = new Vector3(np.X, np.Y, io.GridPosition.Z);
                remaining = 0f;
            }
        }
    }
}
