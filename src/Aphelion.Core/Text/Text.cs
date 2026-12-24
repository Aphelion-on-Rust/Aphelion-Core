using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Aphelion.Mathematics;
using Aphelion.Rendering;

namespace Aphelion.Text;

/// <summary>
/// Bitmap font. <see cref="Default"/> is a built-in 5x7 pixel font (A-Z, 0-9, punctuation; lowercase draws as uppercase).
/// Use <see cref="FromSheet"/> for a monospace sprite-sheet font, or <see cref="FromBmFont"/> for a proportional font in the
/// standard AngelCode BMFont text format (<c>.fnt</c> + page PNG; Hiero, BMFont, ShoeBox and others export it), with kerning.
/// </summary>
public sealed class BitmapFont
{
    sealed class GlyphInfo { public Sprite Sprite = null!; public float W, H, XOff, YOff, XAdvance; }

    static BitmapFont? _default;
    readonly Dictionary<char, Sprite> _glyphs = new();
    Dictionary<char, GlyphInfo>? _bm;
    Dictionary<(char, char), float>? _kern;

    public Texture2D Atlas { get; }
    /// <summary>Cell width (monospace fonts) or 0 for proportional fonts.</summary>
    public int CellWidth { get; private set; }
    /// <summary>Cell height (monospace) or the line height (proportional): the unit that FontSize refers to.</summary>
    public int CellHeight { get; private set; }
    public bool IsProportional => _bm != null;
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

    static readonly System.Text.RegularExpressions.Regex Kv = new(@"(\w+)=(""[^""]*""|\S+)");

    /// <summary>Parses an AngelCode BMFont <b>text</b> descriptor (single page). The page texture dimensions are taken from <paramref name="page"/>.</summary>
    public static BitmapFont FromBmFont(Texture2D page, string fntText)
    {
        var glyphs = new Dictionary<char, GlyphInfo>();
        var kern = new Dictionary<(char, char), float>();
        int lineHeight = 0;
        float F(Dictionary<string, string> d, string k) =>
            d.TryGetValue(k, out var v) && float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 0f;

        foreach (var raw in fntText.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            int sp = line.IndexOf(' ');
            string tag = sp < 0 ? line : line.Substring(0, sp);
            var kv = new Dictionary<string, string>();
            foreach (System.Text.RegularExpressions.Match m in Kv.Matches(line)) kv[m.Groups[1].Value] = m.Groups[2].Value.Trim('"');
            switch (tag)
            {
                case "common": lineHeight = (int)F(kv, "lineHeight"); break;
                case "char":
                    {
                        int id = (int)F(kv, "id");
                        float x = F(kv, "x"), y = F(kv, "y"), w = F(kv, "width"), h = F(kv, "height");
                        var uv = new Vector4(x / page.Width, y / page.Height, w / page.Width, h / page.Height);
                        glyphs[(char)id] = new GlyphInfo
                        {
                            Sprite = new Sprite(page, uv, new Vector2(Math.Max(w, 1f), Math.Max(h, 1f)), Vector2.Zero) { PixelsPerUnit = 1f },
                            W = w, H = h, XOff = F(kv, "xoffset"), YOff = F(kv, "yoffset"), XAdvance = F(kv, "xadvance")
                        };
                        break;
                    }
                case "kerning": kern[((char)(int)F(kv, "first"), (char)(int)F(kv, "second"))] = F(kv, "amount"); break;
            }
        }
        if (glyphs.Count == 0) throw new InvalidDataException("The .fnt text contains no 'char' entries (only the text format is supported).");
        if (lineHeight <= 0) lineHeight = (int)MathF.Ceiling(glyphs.Values.Max(g => g.H + g.YOff));
        var f = new BitmapFont(page, 0, lineHeight) { _bm = glyphs, _kern = kern.Count > 0 ? kern : null };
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
        if (_bm != null)
        {
            if (_bm.TryGetValue(c, out var g) || _bm.TryGetValue('?', out g)) return g.Sprite;
            foreach (var any in _bm.Values) return any.Sprite;
        }
        if (_glyphs.TryGetValue(c, out var s)) return s;
        if (_glyphs.TryGetValue('?', out var q)) return q;
        foreach (var any in _glyphs.Values) return any;   // sheet fonts without '?': use the first glyph
        throw new InvalidOperationException("Font has no glyphs.");
    }

    /// <summary>Width of one line (no newlines) in font pixels, including kerning.</summary>
    public float LineWidth(string line)
    {
        if (_bm == null) return line.Length * CellWidth;
        float w = 0f; char prev = '\0';
        foreach (var ch in line)
        {
            if (!_bm.TryGetValue(ch, out var g) && !_bm.TryGetValue('?', out g)) continue;
            if (_kern != null && prev != '\0' && _kern.TryGetValue((prev, ch), out var k)) w += k;
            w += g.XAdvance; prev = ch;
        }
        return w;
    }

    /// <summary>Pixel size of a text block in the default font.</summary>
    public static Vector2 Measure(string text, float scale = 1f) => Default.MeasureText(text, scale);

    public Vector2 MeasureText(string text, float scale = 1f)
    {
        var lines = text.Split('\n');
        float maxW = 0f;
        foreach (var l in lines) maxW = MathF.Max(maxW, LineWidth(l));
        return new Vector2(maxW, lines.Length * CellHeight) * scale;
    }

    /// <summary>Appends one sprite quad per character. Origin = top-left of the block; lines go downward.
    /// <paramref name="lineAlign"/>: 0 = left, 0.5 = centered, 1 = right (each line inside the block).</summary>
    internal void Layout(string text, Matrix4x4 origin, float scale, Color color, int layer, int order, float depth, List<SpriteDrawItem> into, float lineAlign = 0f)
    {
        var lines = text.Split('\n');
        float maxW = 0f;
        foreach (var l in lines) maxW = MathF.Max(maxW, LineWidth(l));
        for (int li = 0; li < lines.Length; li++)
        {
            float x = (maxW - LineWidth(lines[li])) * lineAlign;
            if (_bm == null)
            {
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
            else
            {
                char prev = '\0';
                foreach (var ch in lines[li])
                {
                    if (!_bm.TryGetValue(ch, out var g) && !_bm.TryGetValue('?', out g)) continue;
                    if (_kern != null && prev != '\0' && _kern.TryGetValue((prev, ch), out var k)) x += k;
                    if (g.W > 0f && g.H > 0f)
                    {
                        var offset = Matrix4x4.CreateTranslation((x + g.XOff) * scale, -(li * CellHeight + g.YOff + g.H) * scale, 0f);
                        into.Add(new SpriteDrawItem
                        {
                            Sprite = g.Sprite, World = offset * origin, Size = new Vector2(g.W, g.H) * scale,
                            Tint = color, SortingLayer = layer, Order = order, Depth = depth
                        });
                    }
                    x += g.XAdvance; prev = ch;
                }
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
