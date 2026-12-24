using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Physics2D;
using Aphelion.Rendering;

namespace Aphelion.Tilemaps;

/// <summary>A palette of equally sized tiles cut from a texture. Tile id 0 means "empty"; id n is tile index n-1.</summary>
public sealed class TileSet
{
    public Texture2D Texture { get; }
    public int TileWidth { get; }
    public int TileHeight { get; }
    public float PixelsPerUnit { get; }
    public Sprite[] Tiles { get; }
    public Vector2 TileWorldSize => new(TileWidth / PixelsPerUnit, TileHeight / PixelsPerUnit);

    public TileSet(Texture2D texture, int tileWidth, int tileHeight, float pixelsPerUnit = 16f)
    {
        Texture = texture; TileWidth = tileWidth; TileHeight = tileHeight; PixelsPerUnit = pixelsPerUnit;
        var list = Sprite.SliceGrid(texture, texture.Width / tileWidth, texture.Height / tileHeight, new Vector2(0, 0));
        foreach (var s in list) s.PixelsPerUnit = pixelsPerUnit;
        Tiles = list.ToArray();
    }

    public Sprite? Get(int id) => id >= 1 && id <= Tiles.Length ? Tiles[id - 1] : null;
}

/// <summary>
/// Orthogonal tile grid. Cell (0,0) is the bottom-left; world Y is up. The entity position is the bottom-left corner of the map.
/// Only tiles inside the camera view are submitted for drawing.
/// </summary>
public sealed class Tilemap : Component
{
    int[] _tiles = new int[0];
    readonly Dictionary<int, (int[] frames, float fps)> _anims = new();
    float _time;

    public TileSet? TileSet { get; set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public int SortingLayer { get; set; } = -10;
    public int OrderInLayer { get; set; }
    public Color Tint { get; set; } = Color.White;
    /// <summary>Tile ids that block movement (used by <see cref="GenerateCollider"/>).</summary>
    public HashSet<int> SolidTiles { get; } = new();

    public Vector2 CellSize => TileSet?.TileWorldSize ?? Vector2.One;

    public void Resize(int width, int height)
    {
        var n = new int[width * height];
        for (int y = 0; y < Math.Min(height, Height); y++)
            for (int x = 0; x < Math.Min(width, Width); x++) n[y * width + x] = _tiles[y * Width + x];
        _tiles = n; Width = width; Height = height;
    }

    /// <summary>Animate a tile: wherever <paramref name="tileId"/> appears it cycles through <paramref name="frameIds"/> at <paramref name="fps"/>.</summary>
    public void AddTileAnimation(int tileId, int[] frameIds, float fps) => _anims[tileId] = (frameIds, fps);

    /// <summary>The tile id actually drawn for <paramref name="id"/> right now (after animation).</summary>
    public int ResolveTile(int id)
    {
        if (_anims.Count == 0 || !_anims.TryGetValue(id, out var a) || a.frames.Length == 0) return id;
        return a.frames[(int)(_time * a.fps) % a.frames.Length];
    }

    protected internal override void Update(float dt) { if (_anims.Count > 0) _time += dt; }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public int Get(int x, int y) => InBounds(x, y) ? _tiles[y * Width + x] : 0;
    public void Set(int x, int y, int id) { if (InBounds(x, y)) _tiles[y * Width + x] = id; }
    public bool IsSolid(int x, int y) => SolidTiles.Contains(Get(x, y));

    /// <summary>Fill the map from text rows; row 0 is the TOP of the map. Characters not in the legend become empty.</summary>
    public void SetFromRows(string[] rows, IReadOnlyDictionary<char, int> legend)
    {
        int h = rows.Length, w = 0;
        foreach (var r in rows) w = Math.Max(w, r.Length);
        _tiles = new int[w * h]; Width = w; Height = h;
        for (int row = 0; row < h; row++)
            for (int x = 0; x < rows[row].Length; x++)
                if (legend.TryGetValue(rows[row][x], out int id)) _tiles[(h - 1 - row) * w + x] = id;
    }

    /// <summary>Fill from rows of ready-made tile ids (row 0 = TOP). Ids are TileSet ids (1-based); 0 = empty.</summary>
    public void SetFromIds(int[][] rowsTopFirst)
    {
        int h = rowsTopFirst.Length, w = 0;
        foreach (var r in rowsTopFirst) w = Math.Max(w, r.Length);
        _tiles = new int[w * h]; Width = w; Height = h;
        for (int row = 0; row < h; row++)
            for (int x = 0; x < rowsTopFirst[row].Length; x++)
                _tiles[(h - 1 - row) * w + x] = Math.Max(0, rowsTopFirst[row][x]);
    }

    public Vector2 CellToWorld(int x, int y)
    {
        var p = Transform.WorldPosition; var c = CellSize;
        return new Vector2(p.X + x * c.X, p.Y + y * c.Y);
    }

    public Vector2 CellCenterToWorld(int x, int y) => CellToWorld(x, y) + CellSize * 0.5f;

    public (int x, int y) WorldToCell(Vector2 world)
    {
        var p = Transform.WorldPosition; var c = CellSize;
        return ((int)MathF.Floor((world.X - p.X) / c.X), (int)MathF.Floor((world.Y - p.Y) / c.Y));
    }

    /// <summary>
    /// Builds a <see cref="CompositeCollider2D"/> on this entity from SolidTiles, merging horizontal runs into single boxes.
    /// Call again after editing tiles.
    /// </summary>
    public CompositeCollider2D GenerateCollider()
    {
        var comp = Entity.GetComponent<CompositeCollider2D>() ?? Entity.AddComponent<CompositeCollider2D>();
        comp.Clear();
        var c = CellSize;
        for (int y = 0; y < Height; y++)
        {
            int x = 0;
            while (x < Width)
            {
                if (!IsSolid(x, y)) { x++; continue; }
                int start = x;
                while (x < Width && IsSolid(x, y)) x++;
                comp.AddBox(new Vector2((start + x) * 0.5f * c.X, (y + 0.5f) * c.Y), new Vector2((x - start) * c.X, c.Y));
            }
        }
        return comp;
    }

    internal void AppendSprites(List<SpriteDrawItem> list, Camera cam)
    {
        if (TileSet == null || Width == 0) return;
        var cell = CellSize; var world = Transform.WorldPosition;
        int x0 = 0, y0 = 0, x1 = Width - 1, y1 = Height - 1;
        if (cam.Projection == ProjectionMode.Orthographic)
        {
            var cp = cam.Transform.WorldPosition;
            float hh = cam.OrthographicSize, hw = hh * cam.Aspect;
            x0 = Math.Max(0, (int)MathF.Floor((cp.X - hw - world.X) / cell.X));
            x1 = Math.Min(Width - 1, (int)MathF.Floor((cp.X + hw - world.X) / cell.X));
            y0 = Math.Max(0, (int)MathF.Floor((cp.Y - hh - world.Y) / cell.Y));
            y1 = Math.Min(Height - 1, (int)MathF.Floor((cp.Y + hh - world.Y) / cell.Y));
        }
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var sprite = TileSet.Get(ResolveTile(_tiles[y * Width + x]));
                if (sprite == null) continue;
                list.Add(new SpriteDrawItem
                {
                    Sprite = sprite, World = Matrix4x4.CreateTranslation(world.X + x * cell.X, world.Y + y * cell.Y, world.Z),
                    Size = cell, Tint = Tint, SortingLayer = SortingLayer, Order = OrderInLayer, Depth = world.Z
                });
            }
    }
}
