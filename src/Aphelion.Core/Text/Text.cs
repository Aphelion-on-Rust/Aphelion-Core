using System;
using System.Collections.Generic;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.Text;

/// <summary>
/// Fixed-cell bitmap font. <see cref="Default"/> is a built-in 5x7 pixel font (A-Z, 0-9, punctuation; lowercase draws as uppercase).
/// Use <see cref="FromSheet"/> to load any monospace sprite-sheet font from a PNG.
/// </summary>
public sealed class BitmapFont
{
    static BitmapFont? _default;
    readonly Dictionary<char, Sprite> _glyphs = new();

    public Texture2D Atlas { get; }
    public int CellWidth { get; }
    public int CellHeight { get; }
    public static BitmapFont Default => _default ??= CreateDefault();

    // kept for the built-in font
    public const int CellW = 8, CellH = 8;

    BitmapFont(Texture2D atlas, int cellW, int cellH)
    {
        Atlas = atlas; CellWidth = cellW; CellHeight = cellH;
    }

    static BitmapFont CreateDefault()
    {
        const int cols = 16, rows = 6;
        var atlas = new Texture2D(cols * CellW, rows * CellH) { Name = "AphelionFont", Filter = FilterMode.Point };
        for (int i = 0; i < cols * rows; i++)
        {
            char ch = (char)(32 + i);
            int cx = (i % cols) * CellW, cy = (i / cols) * CellH;
            if (FontData.Glyphs.TryGetValue(char.ToUpperInvariant(ch), out var rowsData))
                for (int y = 0; y < 7; y++)
                    for (int x = 0; x < 5; x++)
                        if (((rowsData[y] >> (4 - x)) & 1) != 0) atlas.SetPixel(cx + 1 + x, cy + y, Color.White);
        }
        var f = new BitmapFont(atlas, CellW, CellH);
        f.BuildGlyphs(32, cols);
        return f;
    }

    /// <summary>
    /// Builds a font from a texture laid out as a grid of equal cells, row-major, starting at character <paramref name="firstChar"/>
    /// (32 = space for classic ASCII sheets). Glyph pixels should be white/opaque on a transparent background.
    /// </summary>
    public static BitmapFont FromSheet(Texture2D sheet, int cellWidth, int cellHeight, char firstChar = ' ')
    {
        var f = new BitmapFont(sheet, cellWidth, cellHeight);
        f.BuildGlyphs(firstChar, sheet.Width / cellWidth);
        return f;
    }

    void BuildGlyphs(int firstChar, int cols)
    {
        int rows = Atlas.Height / CellHeight;
        for (int i = 0; i < cols * rows; i++)
        {
            int cx = (i % cols) * CellWidth, cy = (i / cols) * CellHeight;
            var uv = new Vector4((float)cx / Atlas.Width, (float)cy / Atlas.Height, (float)CellWidth / Atlas.Width, (float)CellHeight / Atlas.Height);
            _glyphs[(char)(firstChar + i)] = new Sprite(Atlas, uv, new Vector2(CellWidth, CellHeight), Vector2.Zero) { PixelsPerUnit = 1f };
        }
    }

    public Sprite Glyph(char c)
    {
        if (_glyphs.TryGetValue(c, out var s)) return s;
        if (_glyphs.TryGetValue('?', out var q)) return q;
        foreach (var any in _glyphs.Values) return any;   // sheet fonts without '?': use the first glyph
        throw new InvalidOperationException("Font has no glyphs.");
    }

    /// <summary>Pixel size of a text block in the default font.</summary>
    public static Vector2 Measure(string text, float scale = 1f) => Default.MeasureText(text, scale);

    public Vector2 MeasureText(string text, float scale = 1f)
    {
        int maxLen = 0, lines = 1, cur = 0;
        foreach (var ch in text) { if (ch == '\n') { lines++; cur = 0; } else { cur++; if (cur > maxLen) maxLen = cur; } }
        return new Vector2(maxLen * CellWidth, lines * CellHeight) * scale;
    }

    /// <summary>Appends one sprite quad per character. Origin = top-left of the block; lines go downward.
    /// <paramref name="lineAlign"/>: 0 = left, 0.5 = centered, 1 = right (each line inside the block).</summary>
    internal void Layout(string text, Matrix4x4 origin, float scale, Color color, int layer, int order, float depth, List<SpriteDrawItem> into, float lineAlign = 0f)
    {
        var lines = text.Split('\n');
        int maxLen = 0;
        foreach (var l in lines) maxLen = Math.Max(maxLen, l.Length);
        for (int li = 0; li < lines.Length; li++)
        {
            float x = (maxLen - lines[li].Length) * CellWidth * lineAlign;
            foreach (var ch in lines[li])
            {
                if (ch != ' ')
                {
                    var offset = Matrix4x4.CreateTranslation(x * scale, -(li + 1) * CellHeight * scale, 0f);
                    into.Add(new SpriteDrawItem
                    {
                        Sprite = Glyph(ch), World = offset * origin, Size = new Vector2(CellWidth, CellHeight) * scale,
                        Tint = color, SortingLayer = layer, Order = order, Depth = depth
                    });
                }
                x += CellWidth;
            }
        }
    }
}

/// <summary>World-space text; the entity position is the top-left corner of the block. <see cref="Scale"/> is world units per font pixel.</summary>
public sealed class TextRenderer : Component
{
    public string Text { get; set; } = "";
    public Color Color { get; set; } = Color.White;
    public float Scale { get; set; } = 1f / 16f;
    public int SortingLayer { get; set; } = 20;
    public int OrderInLayer { get; set; }
    /// <summary>0 = left aligned, 0.5 = centered, 1 = right aligned (per block).</summary>
    public float Align { get; set; }
    public BitmapFont? Font { get; set; }
    /// <summary>Extra offset of the whole block in world units (used for vertical origin).</summary>
    public Vector2 Offset { get; set; }
    /// <summary>0 = left, 0.5 = centered, 1 = right alignment of each line inside the block.</summary>
    public float LineAlign { get; set; }
    public Color? OutlineColor { get; set; }
    /// <summary>Outline width in world units.</summary>
    public float OutlineThickness { get; set; } = 1f;
    public Color? ShadowColor { get; set; }
    /// <summary>Shadow offset in world units (Y up).</summary>
    public Vector2 ShadowOffset { get; set; } = new(2f, -2f);

    internal void AppendSprites(List<SpriteDrawItem> list)
    {
        if (string.IsNullOrEmpty(Text)) return;
        var font = Font ?? BitmapFont.Default;
        var size = font.MeasureText(Text, Scale);
        var world = Matrix4x4.CreateTranslation(-size.X * Align + Offset.X, Offset.Y, 0f) * Transform.WorldMatrix;
        float z = Transform.WorldPosition.Z;
        if (ShadowColor.HasValue)
            font.Layout(Text, Matrix4x4.CreateTranslation(ShadowOffset.X, ShadowOffset.Y, 0f) * world, Scale, ShadowColor.Value, SortingLayer, OrderInLayer, z - 0.00002f, list, LineAlign);
        if (OutlineColor.HasValue)
        {
            float t = OutlineThickness;
            for (int i = 0; i < 8; i++)
            {
                float a = i * MathF.PI / 4f;
                var d = Matrix4x4.CreateTranslation(MathF.Round(MathF.Cos(a)) * t, MathF.Round(MathF.Sin(a)) * t, 0f);
                font.Layout(Text, d * world, Scale, OutlineColor.Value, SortingLayer, OrderInLayer, z - 0.00001f, list, LineAlign);
            }
        }
        font.Layout(Text, world, Scale, Color, SortingLayer, OrderInLayer, z, list, LineAlign);
    }
}

/// <summary>
/// Screen-space text drawn on top of everything (FPS counter, quick HUDs, the dev error overlay).
/// Positions are in pixels from the top-left corner of the window. For interactive UI use <see cref="Aphelion.UI.Gui"/>.
/// </summary>
public static class DebugOverlay
{
    public sealed class Line { public string Text = ""; public Color Color = Color.White; public float X = 8, Y = 8; public float Scale = 2f; }

    static readonly List<Line> _lines = new();
    static readonly Dictionary<string, Line> _named = new();

    public static bool ShowFps { get; set; }
    public static IReadOnlyList<Line> Lines => _lines;

    /// <summary>Create or update a named line (e.g. "score"). Pass null/empty text to remove it.</summary>
    public static void Set(string key, string? text, float x = 8, float y = 8, float scale = 2f, Color? color = null)
    {
        if (string.IsNullOrEmpty(text)) { if (_named.Remove(key, out var old)) _lines.Remove(old); return; }
        if (!_named.TryGetValue(key, out var l)) { l = new Line(); _named[key] = l; _lines.Add(l); }
        l.Text = text; l.X = x; l.Y = y; l.Scale = scale; l.Color = color ?? Color.White;
    }

    public static void Clear(string key) => Set(key, null);
    public static void ClearAll() { _lines.Clear(); _named.Clear(); }

    internal static void Build(List<SpriteDrawItem> into, float fps)
    {
        foreach (var l in _lines) Emit(l.Text, l.X, l.Y, l.Scale, l.Color, into);
        if (ShowFps) Emit($"{fps:0} FPS", 8, 8, 2f, new Color(1f, 1f, 0.4f), into);
    }

    static void Emit(string text, float x, float y, float scale, Color color, List<SpriteDrawItem> into)
    {
        var origin = Matrix4x4.CreateTranslation(x, -y, 0f);
        BitmapFont.Default.Layout(text, Matrix4x4.CreateTranslation(scale, -scale, 0) * origin, scale, new Color(0, 0, 0, 0.8f), 1000, 0, 0f, into);
        BitmapFont.Default.Layout(text, origin, scale, color, 1000, 1, 0f, into);
    }
}
