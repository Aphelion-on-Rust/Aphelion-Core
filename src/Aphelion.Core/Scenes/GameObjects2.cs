using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Physics2D;
using Aphelion.Rendering;
using Aphelion.Tilemaps;

namespace Aphelion.Scenes;

/// <summary>
/// Groups game objects under one transform. Children's X/Y become relative to the container (numbers are kept, like Phaser),
/// so moving, rotating or scaling the container moves them all. Alpha/tint of the container are not inherited.
/// </summary>
public sealed class Container : GameObject<Container>
{
    readonly List<GameObject> _children = new();
    float _w, _h;

    public IReadOnlyList<GameObject> Children => _children;

    public Container(GameScene scene, float x, float y, params GameObject[] children) : base(scene, "Container", x, y)
    {
        foreach (var c in children) Add(c);
    }

    public Container Add(GameObject child)
    {
        if (child == this || _children.Contains(child)) return this;
        float cx = child.X, cy = child.Y;
        child.Entity.Transform.SetParent(Entity.Transform, false);
        child.X = cx; child.Y = cy;
        var lp = child.Entity.Transform.LocalPosition;
        child.Entity.Transform.LocalPosition = new Vector3(lp.X, lp.Y, (_children.Count + 1) * 0.00001f);   // keep draw order, tiny offset
        _children.Add(child);
        return this;
    }

    /// <summary>Take a child out again; it keeps its current position in the world.</summary>
    public Container Remove(GameObject child)
    {
        if (_children.Remove(child)) child.Entity.Transform.SetParent(null, true);
        return this;
    }

    /// <summary>Size used for the container's bounds (pointer interaction).</summary>
    public Container SetSize(float width, float height) { _w = width; _h = height; return this; }
    public override float Width => _w;
    public override float Height => _h;

    protected override void OnVisibleChanged(bool visible) { foreach (var c in _children) c.Visible = visible; }
    protected override void OnDepthChanged() { foreach (var c in _children) c.Depth = Depth; }
}

/// <summary>
/// Vector-style drawing (rectangles, circles, lines) in Phaser's pixel space (origin top-left, +Y down, relative to this object).
/// Redraw each frame after <see cref="Clear"/> for dynamic shapes, or <see cref="GenerateTexture"/> once to bake a reusable texture.
/// </summary>
public sealed class Graphics : GameObject<Graphics>
{
    enum OpKind { Rect, Circle, Line }
    struct Op { public OpKind Kind; public float X, Y, W, H, R, X2, Y2, Thickness; public Color Color; }

    readonly ShapeBatch _batch;
    readonly List<Op> _ops = new();
    Color _fill = Color.White, _line = Color.White;
    float _lineWidth = 1f;

    public Graphics(GameScene scene, float x, float y) : base(scene, "Graphics", x, y)
    {
        _batch = Entity.AddComponent<ShapeBatch>();
        _batch.White = scene.Shapes.White; _batch.Disc = scene.Shapes.Disc;
    }

    public Graphics FillStyle(uint rgb, float alpha = 1f) { _fill = Colors.FromHex(rgb, alpha); return this; }
    public Graphics LineStyle(float width, uint rgb, float alpha = 1f) { _lineWidth = width; _line = Colors.FromHex(rgb, alpha); return this; }

    public Graphics FillRect(float x, float y, float w, float h)
    {
        _ops.Add(new Op { Kind = OpKind.Rect, X = x, Y = y, W = w, H = h, Color = _fill });
        _batch.Rect(new Vector2(x + w * 0.5f, -(y + h * 0.5f)), new Vector2(w, h), 0f, _fill);
        return this;
    }

    public Graphics FillCircle(float x, float y, float radius)
    {
        _ops.Add(new Op { Kind = OpKind.Circle, X = x, Y = y, R = radius, Color = _fill });
        _batch.Circle(new Vector2(x, -y), radius, _fill);
        return this;
    }

    public Graphics LineBetween(float x1, float y1, float x2, float y2)
    {
        _ops.Add(new Op { Kind = OpKind.Line, X = x1, Y = y1, X2 = x2, Y2 = y2, Thickness = _lineWidth, Color = _line });
        var a = new Vector2(x1, -y1); var b = new Vector2(x2, -y2);
        var d = b - a; float len = d.Length();
        if (len > 1e-4f) _batch.Rect((a + b) * 0.5f, new Vector2(len, _lineWidth), MathF.Atan2(d.Y, d.X), _line);
        return this;
    }

    public Graphics StrokeRect(float x, float y, float w, float h)
    {
        LineBetween(x, y, x + w, y); LineBetween(x + w, y, x + w, y + h);
        LineBetween(x + w, y + h, x, y + h); LineBetween(x, y + h, x, y);
        return this;
    }

    public Graphics StrokeCircle(float x, float y, float radius)
    {
        int n = Math.Max(16, (int)(radius * 0.8f));
        for (int i = 0; i < n; i++)
        {
            float a0 = MathUtil.Pi * 2f * i / n, a1 = MathUtil.Pi * 2f * (i + 1) / n;
            LineBetween(x + MathF.Cos(a0) * radius, y + MathF.Sin(a0) * radius, x + MathF.Cos(a1) * radius, y + MathF.Sin(a1) * radius);
        }
        return this;
    }

    public Graphics Clear() { _ops.Clear(); _batch.Clear(); return this; }

    /// <summary>Rasterizes the current drawing (within 0..width, 0..height) into a texture you can use like any loaded image.</summary>
    public Graphics GenerateTexture(string key, int width, int height)
    {
        var tex = new Texture2D(width, height) { Name = key };
        foreach (var op in _ops)
        {
            int x0, y0, x1, y1;
            switch (op.Kind)
            {
                case OpKind.Rect: x0 = (int)op.X; y0 = (int)op.Y; x1 = (int)MathF.Ceiling(op.X + op.W); y1 = (int)MathF.Ceiling(op.Y + op.H); break;
                case OpKind.Circle: x0 = (int)(op.X - op.R); y0 = (int)(op.Y - op.R); x1 = (int)MathF.Ceiling(op.X + op.R); y1 = (int)MathF.Ceiling(op.Y + op.R); break;
                default:
                    {
                        float pad = op.Thickness;
                        x0 = (int)(MathF.Min(op.X, op.X2) - pad); y0 = (int)(MathF.Min(op.Y, op.Y2) - pad);
                        x1 = (int)MathF.Ceiling(MathF.Max(op.X, op.X2) + pad); y1 = (int)MathF.Ceiling(MathF.Max(op.Y, op.Y2) + pad);
                        break;
                    }
            }
            for (int py = Math.Max(0, y0); py < Math.Min(height, y1); py++)
                for (int px = Math.Max(0, x0); px < Math.Min(width, x1); px++)
                {
                    float cx = px + 0.5f, cy = py + 0.5f;
                    bool hit = op.Kind switch
                    {
                        OpKind.Rect => cx >= op.X && cx <= op.X + op.W && cy >= op.Y && cy <= op.Y + op.H,
                        OpKind.Circle => (cx - op.X) * (cx - op.X) + (cy - op.Y) * (cy - op.Y) <= op.R * op.R,
                        _ => DistToSegment(cx, cy, op.X, op.Y, op.X2, op.Y2) <= op.Thickness * 0.5f
                    };
                    if (hit) tex.SetPixel(px, py, op.Color);
                }
        }
        Scene.Textures.Add(key, tex);
        return this;
    }

    static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
    {
        float dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
        float t = l2 < 1e-6f ? 0f : MathUtil.Saturate(((px - ax) * dx + (py - ay) * dy) / l2);
        float qx = ax + t * dx - px, qy = ay + t * dy - py;
        return MathF.Sqrt(qx * qx + qy * qy);
    }

    public override float Width => 0f;
    public override float Height => 0f;
    protected override void OnDepthChanged() => _batch.OrderInLayer = OrderValue;
    protected override void OnVisibleChanged(bool visible) => _batch.Enabled = visible;
}

/// <summary>
/// A grid of tiles (Phaser's tilemap layer). Tile indices follow Phaser: <c>-1</c> = empty, <c>0..</c> = tile in the tileset image
/// (left-to-right, top-to-bottom). Tile coordinates are (column, row) from the TOP-left. Register collisions with
/// <see cref="SetCollision"/> and then <c>Physics.Add.Collider(player, layer)</c>.
/// </summary>
public sealed class TilemapLayer : GameObject<TilemapLayer>
{
    readonly Tilemap _map;
    readonly TileSet _tileset;
    readonly int _tw, _th;
    bool _registered;

    public TilemapLayer(GameScene scene, float x, float y, string tilesetTexture, int tileWidth, int tileHeight, int[][] data) : base(scene, "TilemapLayer", x, y)
    {
        _tw = tileWidth; _th = tileHeight;
        _tileset = new TileSet(scene.Textures.Get(tilesetTexture).Texture, tileWidth, tileHeight, 1f);
        int rows = data.Length, cols = 0;
        foreach (var r in data) cols = Math.Max(cols, r.Length);
        WidthInTiles = cols; HeightInTiles = rows;

        // The engine tilemap has its origin at the bottom-left; hang it below this object's top-left anchor.
        var tiles = scene.World.CreateEntity("Tiles");
        tiles.Transform.SetParent(Entity.Transform, false);
        tiles.Transform.LocalPosition = new Vector3(0f, -rows * tileHeight, 0f);
        _map = tiles.AddComponent<Tilemap>();
        _map.TileSet = _tileset; _map.SortingLayer = 0;
        var ids = new int[rows][];
        for (int r = 0; r < rows; r++)
        {
            ids[r] = new int[data[r].Length];
            for (int c = 0; c < data[r].Length; c++) ids[r][c] = data[r][c] + 1;   // Phaser -1/0.. -> engine 0/1..
        }
        _map.SetFromIds(ids);
        OriginX = 0f; OriginY = 0f;
    }

    public int WidthInTiles { get; }
    public int HeightInTiles { get; }
    public override float Width => WidthInTiles * _tw;
    public override float Height => HeightInTiles * _th;

    public int GetTileAt(int tileX, int tileY) => _map.Get(tileX, HeightInTiles - 1 - tileY) - 1;

    public TilemapLayer PutTileAt(int tileIndex, int tileX, int tileY)
    {
        _map.Set(tileX, HeightInTiles - 1 - tileY, tileIndex + 1);
        if (_map.SolidTiles.Count > 0) RefreshCollision();
        return this;
    }

    public TilemapLayer RemoveTileAt(int tileX, int tileY) => PutTileAt(-1, tileX, tileY);

    public int WorldToTileX(float worldX) => (int)MathF.Floor((worldX - WorldX) / _tw);
    public int WorldToTileY(float worldY) => (int)MathF.Floor((worldY - WorldY) / _th);
    public float TileToWorldX(int tileX) => WorldX + tileX * _tw;
    public float TileToWorldY(int tileY) => WorldY + tileY * _th;

    /// <summary>Make these tile indices solid.</summary>
    public TilemapLayer SetCollision(params int[] tileIndices)
    {
        foreach (var i in tileIndices) _map.SolidTiles.Add(i + 1);
        return RefreshCollision();
    }

    public TilemapLayer SetCollisionBetween(int start, int stop)
    {
        for (int i = start; i <= stop; i++) _map.SolidTiles.Add(i + 1);
        return RefreshCollision();
    }

    /// <summary>Everything except the listed tile indices is solid.</summary>
    public TilemapLayer SetCollisionByExclusion(params int[] excluded)
    {
        var skip = new HashSet<int>(excluded);
        for (int i = 0; i < _tileset.Tiles.Length; i++) if (!skip.Contains(i)) _map.SolidTiles.Add(i + 1);
        return RefreshCollision();
    }

    /// <summary>Animate a tile: tiles with <paramref name="tileIndex"/> cycle through <paramref name="frameIndices"/> (tileset indices) at <paramref name="fps"/>.</summary>
    public TilemapLayer SetTileAnimation(int tileIndex, int[] frameIndices, float fps)
    {
        var frames = new int[frameIndices.Length];
        for (int i = 0; i < frames.Length; i++) frames[i] = frameIndices[i] + 1;
        _map.AddTileAnimation(tileIndex + 1, frames, fps);
        return this;
    }

    /// <summary>Rebuild the collider after tiles changed (done automatically by <see cref="PutTileAt"/>).</summary>
    public TilemapLayer RefreshCollision()
    {
        var comp = _map.GenerateCollider();
        if (!_registered) { Scene.Physics.RegisterStatic(this, comp); _registered = true; }
        return this;
    }

    protected override void OnDepthChanged() => _map.OrderInLayer = OrderValue;
    protected override void OnColorChanged() => _map.Tint = FinalColor;
    protected override void OnVisibleChanged(bool visible) => _map.Enabled = visible;
}
